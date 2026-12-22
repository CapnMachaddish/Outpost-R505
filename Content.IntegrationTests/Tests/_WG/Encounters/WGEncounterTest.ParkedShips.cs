#nullable enable
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._WG.Encounters;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>A patrol that spares parked ships hails one lying still in its attack zone, and fires once it gets under way or fires first.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGEncounterUsspRemnantPatrolProto => "WGEncounterUsspRemnantPatrol";

    [TestCase(false)]
    [TestCase(true)]
    public async Task ParkedShipsAreHailedNotFiredOn(bool firesFirst)
    {
        var y = firesFirst ? -25000 : -23000;
        EntityUid encounter = default, intruder = default;
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            foreach (var ship in prototypes.Index(WGEncounterUsspRemnantPatrolProto).Ships)
            {
                Assert.That(ship.SparesParked, Is.True, $"The Union patrol's {ship.Key} fires on parked ships.");
            }

            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototypes.Index(WGTestAuditZoneGuardedProto),
                new MapCoordinates(new Vector2(23000, y), MapData.MapId), out encounter), Is.True);
            SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["guarded"].SparesParked = true;

            var grid = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId);
            intruder = grid.Owner;
            Server.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(intruder, new EntityCoordinates(MapData.MapUid, new Vector2(23100, y)));
            transform.SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(intruder, new Vector2(0.5f)));
        });
        await RunTicks(150);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["guarded"];
            Assert.That(state.Warned.ContainsKey(intruder), Is.True, "A parked ship is still hailed.");
            Assert.That(state.Engaged, Is.Empty, "A parked ship was fired on.");
            if (firesFirst)
            {
                Assert.That(Server.System<WGCrewAlertSystem>().ReportIncomingFire(state.Grid, state.Group, intruder), Is.True);
                return;
            }

            // Slow enough to stay in the attack zone until the next look.
            var body = SEntMan.EnsureComponent<PhysicsComponent>(intruder);
            var physics = Server.System<SharedPhysicsSystem>();
            physics.SetBodyType(intruder, BodyType.Dynamic, body: body);
            physics.SetLinearDamping(intruder, body, 0f);
            physics.SetLinearVelocity(intruder, new Vector2(0f, 4f), body: body);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["guarded"];
            Assert.That(state.Engaged.Contains(intruder), Is.True,
                firesFirst ? "A parked ship that fired first was let be." : "A ship under way in the attack zone was let be.");
            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(MapData.MapUid, Vector2.Zero));
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(intruder);
        });
        await RunTicks(10);
    }
}
