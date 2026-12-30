#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Liquids;
using Content.Server.Chemistry.Components;
using Content.Server.Forensics;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Sinks;

/// <summary>Washing hands at a sink, and wetting and wringing out rags, towels and mops there.</summary>
[TestFixture]
public sealed class SinkTest
{
    private const string Evidence = "deadbeef";

    [TestCase("RagItem", 30)]
    [TestCase("TowelColorWhite", 30)]
    [TestCase("MopItem", 100)]
    public async Task ClothIsWrungAndSoaked(string id, int size)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pos = await Prepare(pair);
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var (user, sink) = Scene(em, pos, "Sink");
            var held = Hold(em, user, id, pos);
            Fill(em, held, new Solution("Water", 5), new Solution("Blood", 10));

            Assert.That(em.System<SharedInteractionSystem>().InteractUsing(user, GetHeld(em, user), sink, pos));
            Assert.Multiple(() =>
            {
                Assert.That(held.Comp.Solution.Volume.Float(), Is.EqualTo(size));
                Assert.That(held.Comp.Solution.GetTotalPrototypeQuantity("Water").Float(), Is.EqualTo(size));
                Assert.That(Get(em, sink, "drainBuffer").Comp.Solution.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(10));
                Assert.That(Get(em, sink, "tank").Comp.Solution.Volume.Float(), Is.EqualTo(500 - (size - 5)));
            });
            Clean(em, user, sink);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WringOutEmptiesTheRag()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pos = await Prepare(pair);
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var (user, sink) = Scene(em, pos, "Sink");
            var held = Hold(em, user, "RagItem", pos);
            Assert.That(FindVerb(em, user, sink, "wg-sink-verb-wring"), Is.Null, "A dry rag can be wrung out.");

            Fill(em, held, new Solution("Water", 20), new Solution("Blood", 10));
            var verb = FindVerb(em, user, sink, "wg-sink-verb-wring");
            Assert.That(verb, Is.Not.Null);
            verb!.Act!.Invoke();
            Assert.That(held.Comp.Solution.Volume.Float(), Is.Zero);
            Assert.That(Get(em, sink, "drainBuffer").Comp.Solution.Volume.Float(), Is.EqualTo(30));
            Clean(em, user, sink);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Washing takes stains off the skin and gloves and costs 5u, but leaves all evidence.</summary>
    [Test]
    public async Task WashingHandsKeepsEvidence()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var pos = await Prepare(pair);
        EntityUid user = default, sink = default, gloves = default, coat = default;
        await server.WaitAssertion(() =>
        {
            (user, sink) = Scene(em, pos, "Sink");
            Assert.That(FindVerb(em, user, sink, "wg-sink-verb-wash"), Is.Not.Null);
            var coats = em.System<WGCoatingSystem>();
            var inventory = em.System<InventorySystem>();
            coats.Stain(user, Color.Red, WGFinish.Blood, 1f);
            gloves = em.SpawnAttachedTo("ClothingHandsGlovesColorBlack", pos);
            Assert.That(inventory.TryEquip(user, gloves, "gloves", silent: true, force: true));
            coat = em.SpawnAttachedTo("ClothingOuterCoatLab", pos);
            Assert.That(inventory.TryEquip(user, coat, "outerClothing", silent: true, force: true));
            coats.Stain(gloves, Color.Red, WGFinish.Blood, 1f);
            coats.Stain(coat, Color.Red, WGFinish.Blood, 1f);
            foreach (var uid in new[] { user, gloves, coat })
            {
                var forensics = em.EnsureComponent<ForensicsComponent>(uid);
                forensics.Fingerprints.Add(Evidence);
                forensics.Fibers.Add(Evidence);
                forensics.Residues.Add(Evidence);
                forensics.DNAs.Add(Evidence);
            }

            Assert.That(em.System<SharedInteractionSystem>().InteractHand(user, sink));
            Assert.That(em.HasComponent<WGCoatingComponent>(gloves), "The gloves were clean before the wash was done.");
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<WGCoatingComponent>(gloves), Is.False);
                Assert.That(Stained(em, user), Is.Zero, "The skin is still stained.");
                Assert.That(Stained(em, coat), Is.Zero, "The coat is still stained.");
                Assert.That(Get(em, sink, "tank").Comp.Solution.Volume.Float(), Is.EqualTo(495));
                foreach (var uid in new[] { user, gloves, coat })
                {
                    var forensics = em.GetComponent<ForensicsComponent>(uid);
                    Assert.That(forensics.Fingerprints, Does.Contain(Evidence));
                    Assert.That(forensics.Fibers, Does.Contain(Evidence));
                    Assert.That(forensics.Residues, Does.Contain(Evidence));
                    Assert.That(forensics.DNAs, Does.Contain(Evidence));
                }
            });
            Clean(em, user, sink);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Washing takes blood, but no other stain, off the outermost clothing only.</summary>
    [TestCase(WGFinish.Blood, true, 0f, 1f)]
    [TestCase(WGFinish.Blood, false, 0f, 0f)]
    [TestCase(WGFinish.Oil, true, 1f, 1f)]
    public async Task WashingCleansBloodOffOuterClothes(WGFinish finish, bool coated, float outer, float under)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var pos = await Prepare(pair);
        EntityUid user = default, sink = default, coat = default, suit = default;
        await server.WaitAssertion(() =>
        {
            (user, sink) = Scene(em, pos, "Sink");
            var coats = em.System<WGCoatingSystem>();
            var inventory = em.System<InventorySystem>();
            suit = em.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", pos);
            Assert.That(inventory.TryEquip(user, suit, "jumpsuit", silent: true, force: true));
            coats.Stain(suit, Color.Red, finish, 1f);
            if (coated)
            {
                coat = em.SpawnAttachedTo("ClothingOuterCoatLab", pos);
                Assert.That(inventory.TryEquip(user, coat, "outerClothing", silent: true, force: true));
                coats.Stain(coat, Color.Red, finish, 1f);
            }

            Assert.That(em.System<SharedInteractionSystem>().InteractHand(user, sink));
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            if (coated)
                Assert.That(Stained(em, coat), Is.EqualTo(outer), "coat");
            Assert.That(Stained(em, suit), Is.EqualTo(under), "jumpsuit");
            Assert.That(Get(em, sink, "tank").Comp.Solution.Volume.Float(), Is.EqualTo(495));
            Clean(em, user, sink);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>No water, or water with something in it, washes nothing.</summary>
    [TestCase(0, 0)]
    [TestCase(100, 1)]
    public async Task BadWaterWashesNothing(int water, int blood)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var pos = await Prepare(pair);
        EntityUid user = default, sink = default;
        await server.WaitAssertion(() =>
        {
            (user, sink) = Scene(em, pos, "Sink");
            em.System<WGCoatingSystem>().Stain(user, Color.Red, WGFinish.Blood, 1f);
            Fill(em, Get(em, sink, "tank"), new Solution("Water", water), new Solution("Blood", blood));
            Assert.That(em.System<SharedInteractionSystem>().InteractHand(user, sink), "The sink did not answer.");
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGCoatingComponent>(user).Own.Coverage, Is.EqualTo(1f));
            Assert.That(Get(em, sink, "tank").Comp.Solution.Volume.Float(), Is.EqualTo(water + blood));
            Clean(em, user, sink);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The ice box is built from a sink but has no tap.</summary>
    [Test]
    public async Task IceBoxIsNoSink()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pos = await Prepare(pair);
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var (user, box) = Scene(em, pos, "Icebox");
            Assert.That(FindVerb(em, user, box, "wg-sink-verb-wash"), Is.Null);
            var held = Hold(em, user, "RagItem", pos);
            Fill(em, held, new Solution("Blood", 10));
            em.System<SharedInteractionSystem>().InteractUsing(user, GetHeld(em, user), box, pos);
            Assert.That(held.Comp.Solution.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(10));
            Assert.That(FindVerb(em, user, box, "wg-sink-verb-wring"), Is.Null);
            Clean(em, user, box);
        });
        await pair.CleanReturnAsync();
    }

    private static async Task<EntityCoordinates> Prepare(Pair.TestPair pair)
    {
        return (await pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f, 0.5f));
    }

    /// <summary>Someone the vacuum can't hurt, at a sink that doesn't refill itself.</summary>
    private static (EntityUid User, EntityUid Sink) Scene(IEntityManager em, EntityCoordinates pos, string id)
    {
        var sink = em.SpawnAttachedTo(id, pos);
        em.RemoveComponent<SolutionRegenerationComponent>(sink);
        var user = em.SpawnAttachedTo("MobHuman", pos);
        em.System<SharedGodmodeSystem>().EnableGodmode(user);
        return (user, sink);
    }

    private static Entity<SolutionComponent> Hold(IEntityManager em, EntityUid user, string id, EntityCoordinates pos)
    {
        var item = em.SpawnAttachedTo(id, pos);
        Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(user, item));
        var held = Get(em, item, AbsorbentComponent.SolutionName);
        em.System<SharedSolutionContainerSystem>().RemoveAllSolution(held);
        return held;
    }

    private static float Stained(IEntityManager em, EntityUid uid)
    {
        return em.TryGetComponent(uid, out WGCoatingComponent? coat) ? coat.Own.Coverage : 0f;
    }

    private static EntityUid GetHeld(IEntityManager em, EntityUid user)
    {
        return em.System<SharedHandsSystem>().EnumerateHeld(user).Single();
    }

    private static Entity<SolutionComponent> Get(IEntityManager em, EntityUid uid, string name)
    {
        Assert.That(em.System<SharedSolutionContainerSystem>().TryGetSolution(uid, name, out var solution, out _));
        return solution!.Value;
    }

    /// <summary>Replaces what a solution holds.</summary>
    private static void Fill(IEntityManager em, Entity<SolutionComponent> target, params Solution[] contents)
    {
        var solutions = em.System<SharedSolutionContainerSystem>();
        solutions.RemoveAllSolution(target);
        foreach (var part in contents)
        {
            if (part.Volume > FixedPoint2.Zero)
                Assert.That(solutions.TryAddSolution(target, part));
        }
    }

    private static Verb? FindVerb(IEntityManager em, EntityUid user, EntityUid sink, string text)
    {
        return em.System<SharedVerbSystem>()
            .GetLocalVerbs(sink, user, typeof(AlternativeVerb))
            .FirstOrDefault(verb => verb.Text == Loc.GetString(text));
    }

    private static void Clean(IEntityManager em, EntityUid user, EntityUid sink)
    {
        em.DeleteEntity(user);
        em.DeleteEntity(sink);
    }
}
