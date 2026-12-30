#nullable enable
using System.Numerics;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Lattice;
using Content.Shared._WG.CodaSites;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Rests;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>Report 2557: a player in the Coda draws no ordinary encounter there; Feedback and the Coda's own encounters are as before.</summary>
[TestFixture]
[TestOf(typeof(WGEncounterSchedulerSystem))]
public sealed class WGEncounterCodaTest
{
    private const string Ordinary = "WGTestCodaOrdinary";
    private const string CodaBound = "WGTestCodaBound";

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgEncounter
  id: WGTestCodaOrdinary
  name: wg-encounter-name-convoy
  start: Manual
  minDistance: 500
  maxDistance: 1000
  ships:
  - key: ship
    vessel: Piva

- type: wgEncounter
  id: WGTestCodaBound
  name: wg-encounter-name-convoy
  start: Manual
  minDistance: 70000
  maxDistance: 74000
  latticeBand: 4
  ships:
  - key: ship
    vessel: Piva
";

    [Test]
    public async Task OrdinaryEncountersStayOutOfTheCoda()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            // Neither a Coda site nor a Rest may bring an anchor of its own.
            server.CfgMan.SetCVar(WGCodaSiteCVars.AutoPlace, false);
            server.CfgMan.SetCVar(WGRestCVars.Count, 0);
            var lattice = entMan.System<WGLatticeSystem>();
            lattice.Setup(map.MapUid);
            var scheduler = entMan.System<WGEncounterSchedulerSystem>();
            var ordinary = server.ProtoMan.Index<WGEncounterPrototype>(Ordinary);
            var bound = server.ProtoMan.Index<WGEncounterPrototype>(CodaBound);

            var body = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(0f, -58000f), map.MapId));
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.GetSessionById(pair.Client.Session!.UserId), body);
            Assert.That(scheduler.TryPlaceInOpenSpace(ordinary, out var feedback), Is.True, "Feedback still takes ordinary encounters.");
            Assert.That(lattice.BandAt(map.MapUid, feedback.Position), Is.EqualTo(3));

            entMan.System<SharedTransformSystem>().SetWorldPosition(body, new Vector2(72000f, 0f));
            Assert.That(scheduler.TryPlaceInOpenSpace(ordinary, out _), Is.False, "An ordinary encounter was placed in the Coda.");
            Assert.That(scheduler.TryPlaceInOpenSpace(bound, out var coda), Is.True, "The Coda's own encounters lost their place.");
            Assert.That(lattice.BandAt(map.MapUid, coda.Position), Is.EqualTo(4));

            server.CfgMan.SetCVar(WGCodaSiteCVars.AutoPlace, WGCodaSiteCVars.AutoPlace.DefaultValue);
            server.CfgMan.SetCVar(WGRestCVars.Count, WGRestCVars.Count.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }
}
