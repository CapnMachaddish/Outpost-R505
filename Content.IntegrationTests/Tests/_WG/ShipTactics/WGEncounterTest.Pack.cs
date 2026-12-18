#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipTactics;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>Ships of one side sent at the same vessel fight it as a pack.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestPackProto => "WGTestPack";

    [TestPrototypes]
    private const string PackPrototypes = @"
- type: wgEncounter
  id: WGTestPack
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: one
    vessel: WGDredger
    side: raiders
    skill: Regular
    playerTargetsOnly: true
  - key: two
    vessel: WGDredger
    offset: 200, 0
    side: raiders
    skill: Regular
    playerTargetsOnly: true
";

    /// <summary>
    /// Two ships of a side ordered onto one vessel become a pack: both are given the vessel as their target, a role
    /// and a ring, their pilots an orbit to hold, and they give their own flying back when the order is lifted.
    /// </summary>
    [Test]
    public async Task ShipsAttackingOneVesselFlyAsAPack()
    {
        EntityUid encounter = default, prey = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestPackProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-39000, -37000), MapData.MapId), out encounter), Is.True);

            var grid = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId);
            prey = grid.Owner;
            Server.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
            Server.System<SharedTransformSystem>().SetCoordinates(prey, new EntityCoordinates(MapData.MapUid, new Vector2(-39000, -36200)));
        });

        // The crews walk to their posts and the plant comes up before a ship can be ordered anywhere.
        await RunTicks(120);
        await Server.WaitAssertion(() =>
        {
            var encounters = Server.System<WGEncounterSystem>();
            foreach (var key in new[] { "one", "two" })
            {
                Assert.That(encounters.SetOrders(encounter, key, new List<WGCrewObjective>
                {
                    new() { Kind = WGCrewObjectiveKind.Attack, Target = SEntMan.GetNetEntity(prey) },
                }), Is.True);
            }
        });

        var ships = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships;
        var (one, two) = (ships["one"].Grid, ships["two"].Grid);
        await WaitUntilServer(() => tactics.PackOf(one).Count == 2, 1500);
        await Server.WaitAssertion(() =>
        {
            Assert.That(tactics.PackOf(one), Is.EquivalentTo(new[] { one, two }), "Both ships of the side are one pack.");
            Assert.That(tactics.FocusOf(one), Is.EqualTo(prey));
            Assert.That(tactics.FocusOf(two), Is.EqualTo(prey));
            Assert.That(tactics.RoleOf(one), Is.EqualTo(WGTacticRole.Wolf), "A hull this size circles close.");

            var pilots = SEntMan.EntityQuery<WGPilotDutyComponent>().Where(duty => duty.FocusTarget == prey).ToList();
            Assert.That(pilots, Has.Count.EqualTo(2), "Each pilot is told the pack's target.");
            Assert.That(pilots.All(duty => duty.AttackRadius != null && duty.AttackSpeed != null), Is.True, "And is given an orbit to hold.");
            Assert.That(pilots.Select(duty => duty.AttackClockwise).Distinct().Count(), Is.EqualTo(1), "Two wolves share one ring.");

            var gunners = SEntMan.EntityQuery<WGGunnerDutyComponent>().Where(duty => duty.Focus == prey).ToList();
            Assert.That(gunners, Is.Not.Empty, "The guns are given the same target.");

            // Orders lifted: the ships hold, and get their own flying back.
            var encounters = Server.System<WGEncounterSystem>();
            foreach (var key in new[] { "one", "two" })
                encounters.SetOrders(encounter, key, new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
        });

        await WaitUntilServer(() => tactics.PackOf(one).Count == 0, 600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(tactics.RoleOf(one), Is.Null);
            Assert.That(SEntMan.EntityQuery<WGPilotDutyComponent>().Any(duty => duty.FocusTarget == prey || duty.AttackRadius != null), Is.False,
                "No pilot keeps a plan from a fight that is over.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }
}
