#nullable enable
using System.Linq;
using Content.Server._WG.Liquids;
using Content.Server._WG.RaceResomi.Fussing;
using Content.Server.Forensics;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Traits;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceResomi;

/// <summary>A Resomi brushes someone clean and picks out one splinter, and takes no evidence away.</summary>
[TestFixture]
[TestOf(typeof(WGFussSystem))]
public sealed class FussingTest
{
    [Test]
    public async Task CleansClothesAndKeepsEvidence()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var coating = server.System<WGCoatingSystem>();
            var bird = Fusser(entMan, map);
            var human = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            var coat = ResomiTestKit.Place(entMan, map, "ClothingOuterCoatLab", 2, 2);
            Assert.That(server.System<InventorySystem>().TryEquip(human, coat, "outerClothing", silent: true, force: true), Is.True);

            coating.Stain(human, Color.Red, WGFinish.Blood, 0.8f);
            var evidence = entMan.EnsureComponent<ForensicsComponent>(coat);
            evidence.DNAs.Add("VICTIM");
            evidence.Fingerprints.Add("PRINT");
            Assert.That(coating.IsStained(human), Is.True);

            server.System<WGFussSystem>().Fuss(bird, human);
            Assert.Multiple(() =>
            {
                Assert.That(coating.IsStained(human), Is.False, "the blood stayed");
                Assert.That(evidence.DNAs, Does.Contain("VICTIM"), "the DNA went with the blood");
                Assert.That(evidence.Fingerprints, Does.Contain("PRINT"));
                Assert.That(evidence.DNAs, Does.Contain(entMan.GetComponent<DnaComponent>(bird).DNA), "it left no trace of its own");
            });

            // Fuel is a danger, not dirt.
            coating.Stain(human, Color.Black, WGFinish.Oil, 0.5f);
            server.System<WGFussSystem>().Fuss(bird, human);
            Assert.That(coating.IsStained(human), Is.True, "oil came off");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What is lodged, how bad the wound is, and whether one of the two comes out.</summary>
    [TestCase("WGWolfmedShrapnelWound", "WGWolfmedShrapnelFragment", 10f, true)]
    [TestCase("WGWolfmedShrapnelWound", "WGWolfmedShrapnelFragment", 40f, false)]
    [TestCase("WGWolfmedLodgedRoundWound", "WGWolfmedSpentRound", 10f, false)]
    public async Task PicksOneSplinter(string wound, string item, float severity, bool expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var embedded = server.System<WolfmedEmbeddedObjectSystem>();
            var bird = Fusser(entMan, map);
            var human = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            var arm = server.System<SharedBodySystem>().GetBodyChildren(human).First(part => part.Component.PartType == BodyPartType.Arm).Id;
            var made = server.System<WoundSystem>().CreateOrMergeWound(arm, wound, FixedPoint2.New(severity));
            Assert.That(made, Is.Not.Null);
            embedded.Add(made!.Value, item, 2, 6);
            Assert.That(embedded.GetPartCount(arm), Is.EqualTo(2));

            server.System<WGFussSystem>().Fuss(bird, human);
            Assert.That(embedded.GetPartCount(arm), Is.EqualTo(expected ? 1 : 2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WhoIsLeftAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var fussing = server.System<WGFussSystem>();
            var bird = Fusser(entMan, map);

            var averse = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            entMan.AddComponents(averse, server.ProtoMan.Index<TraitPrototype>("WGTouchAverse").Components, false);
            Assert.That(entMan.GetComponent<WGTouchComponent>(averse).Averse, Is.True, "Precondition: the trait changed.");
            Assert.That(fussing.TryStart(bird, averse), Is.False, "fussed over someone who hates it");

            var dead = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            Assert.That(fussing.TryStart(bird, dead), Is.False, "cleaned a corpse");

            var fallen = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            server.System<SharedStunSystem>().TryKnockdown(fallen, TimeSpan.FromSeconds(5), true);
            Assert.That(fussing.TryStart(bird, fallen), Is.False, "fussed over someone who can't step away");

            var friend = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            fussing.Fuss(bird, friend);
            Assert.That(fussing.TryStart(bird, friend), Is.False, "no wait for the same person");

            var other = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            Assert.That(fussing.TryStart(bird, other), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone who sits by choice can get up, and someone stunned in the same chair can't.</summary>
    [Test]
    public async Task SittingIsFine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);
        EntityUid human = default;

        await server.WaitAssertion(() =>
        {
            human = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Human, 2, 2);
            var chair = ResomiTestKit.Place(entMan, map, "Chair", 2, 2);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(human, human, chair), Is.True);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            var fussing = server.System<WGFussSystem>();
            Assert.That(fussing.CanStepAway(human), Is.True);
            server.System<SharedStunSystem>().TryStun(human, TimeSpan.FromSeconds(5), true);
            Assert.That(fussing.CanStepAway(human), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static Entity<WGFusserComponent> Fusser(IEntityManager entMan, TestMapData map)
    {
        var bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
        return (bird, entMan.GetComponent<WGFusserComponent>(bird));
    }
}
