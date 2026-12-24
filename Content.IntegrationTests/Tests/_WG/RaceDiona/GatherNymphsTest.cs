#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.Cloning;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Systems;
using Content.Server.Materials;
using Content.Server.NPC.HTN;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Species;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>With both other nymphs of its own body beside it, a Diona comes back as itself. Without them it is a stranger, as ever.</summary>
[TestFixture]
[TestOf(typeof(WGGestaltSystem))]
public sealed class GatherNymphsTest
{
    private const string Name = "The First of Quiet Leaves";
    private static readonly Color Skin = Color.FromHex("#336699");

    [Test]
    public async Task ComesBackAsItself()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var split = await Split(pair);

        await server.WaitPost(() => Reform(entMan, split.Head));
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            var body = Body(entMan, split.Mind);
            Assert.That(entMan.Deleted(split.Head), Is.True);
            Assert.That(split.Others.All(uid => entMan.Deleted(uid)), Is.True, "a nymph was left over");
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityName, Is.EqualTo(Name));
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(body).SkinColor, Is.EqualTo(Skin));
            Assert.That(entMan.GetComponent<CompanyComponent>(body).CompanyName.Id, Is.EqualTo("TSF"));
            Assert.That(entMan.HasComponent<BankAccountComponent>(body), Is.True);
            Assert.That(entMan.HasComponent<IsDeadICComponent>(body), Is.False, "counts as dead, which a clone doesn't");
            entMan.DeleteEntity(split.Mind);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ComesBackAsAStrangerAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var split = await Split(pair);
        EntityUid tank = default;

        await server.WaitPost(() =>
        {
            tank = DionaTestKit.HangTank(entMan, split.Head);
            foreach (var other in split.Others)
            {
                entMan.DeleteEntity(other);
            }

            Reform(entMan, split.Head);
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            var body = Body(entMan, split.Mind);
            Assert.That(body, Is.Not.EqualTo(split.Head), "could not reform alone");
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityName, Is.Not.EqualTo(Name));
            Assert.That(entMan.HasComponent<IsDeadICComponent>(body), Is.True);
            Assert.That(entMan.Deleted(tank), Is.False, "what hung on it went with it");
            entMan.DeleteEntity(split.Mind);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A nymph too far off, one a ghost plays and another Diona's don't count, and nothing happens to them.</summary>
    [Test]
    public async Task RefusesWhatIsNotItsOwn([Values] bool played)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var split = await Split(pair);
        var grid = pair.TestMap!.Grid.Owner;

        EntityUid ghostMind = default, stranger = default;
        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            if (played)
            {
                ghostMind = minds.CreateMind(null, "Ghost");
                minds.TransferTo(ghostMind, split.Others[0]);
            }
            else
            {
                entMan.System<SharedTransformSystem>().SetCoordinates(split.Others[0], DionaTestKit.At(grid, 6, 6));
            }

            stranger = entMan.SpawnAttachedTo("OrganDionaNymphLungs", DionaTestKit.At(grid, 1, 2));
            Reform(entMan, split.Head);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGGestaltMemoryComponent>(split.Head).Gathering, Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(split.Head), Is.False, "began without a warning");

            // The second press goes ahead without them.
            Reform(entMan, split.Head);
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            var body = Body(entMan, split.Mind);
            Assert.That(body, Is.Not.EqualTo(split.Head));
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityName, Is.Not.EqualTo(Name));
            Assert.That(split.Others.Any(uid => entMan.Deleted(uid)), Is.False, "used up a nymph for a stranger's body");
            Assert.That(entMan.Deleted(stranger), Is.False);
            if (played)
            {
                Assert.That(Body(entMan, ghostMind), Is.EqualTo(split.Others[0]), "threw a player out of their nymph");
                entMan.DeleteEntity(ghostMind);
            }

            entMan.DeleteEntity(split.Mind);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone else in the head nymph can't become the Diona it came from.</summary>
    [Test]
    public async Task RefusesAnotherMindInTheHead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var split = await Split(pair);

        EntityUid thief = default;
        await server.WaitPost(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(split.Mind, null, createGhost: false);
            thief = minds.CreateMind(null, "Thief");
            minds.TransferTo(thief, split.Head);
            Reform(entMan, split.Head);
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            var body = Body(entMan, thief);
            Assert.That(body, Is.Not.EqualTo(split.Head));
            Assert.That(entMan.GetComponent<MetaDataComponent>(body).EntityName, Is.Not.EqualTo(Name));
            Assert.That(split.Others.Any(uid => entMan.Deleted(uid)), Is.False);
            entMan.DeleteEntity(thief);
            entMan.DeleteEntity(split.Mind);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Nobody is in two bodies: not beside a clone, and no clone beside a gathered body.</summary>
    [Test]
    public async Task NeverTwoBodies()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var split = await Split(pair);
        var cloning = entMan.System<GeneticCloningSystem>();
        var at = pair.TestMap!.MapCoords;

        EntityUid clone = default;
        await server.WaitAssertion(() =>
        {
            var record = entMan.GetComponent<WGGestaltMemoryComponent>(split.Head).Record;
            clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), at);
            Reform(entMan, split.Head);
            Assert.That(entMan.GetComponent<WGGestaltMemoryComponent>(split.Head).Gathering, Is.False, "gathered beside a clone");
            entMan.DeleteEntity(clone);
        });
        await pair.RunSeconds(16);

        GeneticRecord? kept = null;
        await server.WaitPost(() =>
        {
            kept = entMan.GetComponent<WGGestaltMemoryComponent>(split.Head).Record;
            Reform(entMan, split.Head);
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<MetaDataComponent>(Body(entMan, split.Mind)).EntityName, Is.EqualTo(Name));
            var pod = entMan.Spawn("CloningPod", at);
            var comp = entMan.GetComponent<CloningPodComponent>(pod);
            entMan.System<MaterialStorageSystem>().TryChangeMaterialAmount(pod, comp.RequiredMaterial, 100000);
            Assert.That(cloning.TryCloning(pod, kept!, comp), Is.False, "cloned someone who gathered their body");
            entMan.DeleteEntity(pod);
            entMan.DeleteEntity(split.Mind);
        });

        await pair.CleanReturnAsync();
    }

    private static void Reform(IEntityManager entMan, EntityUid head)
    {
        entMan.EventBus.RaiseLocalEvent(head, new ReformSystem.ReformEvent());
    }

    private static EntityUid Body(IEntityManager entMan, EntityUid mind)
    {
        return entMan.GetComponent<MindComponent>(mind).OwnedEntity ?? EntityUid.Invalid;
    }

    /// <summary>A Diona the player is in comes apart, and its three nymphs stand side by side.</summary>
    private static async Task<(EntityUid Mind, EntityUid Head, List<EntityUid> Others)> Split(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        EntityUid mind = default, head = default;
        var others = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var diona = entMan.SpawnAttachedTo("MobDiona", DionaTestKit.At(grid, 2, 2));
            entMan.System<MetaDataSystem>().SetEntityName(diona, Name);
            entMan.System<SharedHumanoidAppearanceSystem>().SetSkinColor(diona, Skin, verify: false);
            entMan.EnsureComponent<CompanyComponent>(diona).CompanyName = "TSF";
            entMan.EnsureComponent<BankAccountComponent>(diona);

            var minds = entMan.System<SharedMindSystem>();
            var session = server.PlayerMan.Sessions.First();
            mind = minds.CreateMind(session.UserId, Name);
            minds.TransferTo(mind, diona);
            entMan.System<BodySystem>().GibBody(diona, gibOrgans: true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            head = Body(entMan, mind);
            var query = entMan.EntityQueryEnumerator<WGGestaltNymphComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (uid != head)
                    others.Add(uid);
            }

            Assert.That(entMan.HasComponent<WGGestaltMemoryComponent>(head), Is.True, "the head forgot who it was");
            Assert.That(others, Has.Count.EqualTo(2));

            // The furthest is a tile and a half from the head, well inside its reach.
            var x = 2f;
            foreach (var nymph in others.Append(head))
            {
                DionaTestKit.Protect(entMan, nymph);
                entMan.RemoveComponent<HTNComponent>(nymph);
                entMan.System<SharedTransformSystem>().SetCoordinates(nymph, new EntityCoordinates(grid, new Vector2(x, 3.5f)));
                x += 0.75f;
                entMan.System<SharedPhysicsSystem>().SetLinearVelocity(nymph, Vector2.Zero);
            }
        });

        return (mind, head, others);
    }
}
