#nullable enable
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._WG.Encounters;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>A contract gunship fires first only inside the warning ring players see on the radar.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGContractTargetGunshipProto => "WGContractTargetGunship";

    /// <summary>
    /// A ship just outside the gunship's warning ring is not targeted; inside the attack ring it is; back outside the
    /// warning ring, though still inside the gunship's disengage range, it is let go.
    /// </summary>
    [Test]
    public async Task GunshipTargetsOnlyInsideItsZone()
    {
        EntityUid encounter = default, intruder = default;
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGContractTargetGunshipProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(58000, -64000), MapData.MapId), out encounter), Is.True);

            var grid = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId);
            intruder = grid.Owner;
            Server.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
            var state = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["target"];
            Assert.That(state.WarnRange, Is.GreaterThan(state.AttackRange), "The gunship warns before it fires.");
            PlaceFromGunship(state.Grid, intruder, state.WarnRange + 100f);
            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(intruder, new Vector2(0.5f)));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["target"];
            Assert.That(state.Engaged, Does.Not.Contain(intruder), "Outside the warning ring is outside the attack zone.");
            Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(state.Grid, state.Group), Does.Not.Contain(intruder),
                "Nothing outside the warning ring is a target.");
            PlaceFromGunship(state.Grid, intruder, state.AttackRange * 0.75f);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["target"];
            Assert.That(state.Engaged, Does.Contain(intruder), "Inside the attack ring it is engaged.");
            Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(state.Grid, state.Group), Does.Contain(intruder),
                "Inside the attack ring it is a target.");
            PlaceFromGunship(state.Grid, intruder, state.WarnRange + 150f);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["target"];
            Assert.That(state.Engaged, Does.Not.Contain(intruder), "Past the warning ring it is let go.");
            Assert.That(Server.System<WGCrewAlertSystem>().GetHostileShips(state.Grid, state.Group), Does.Not.Contain(intruder),
                "Past the warning ring the guns stop, though it is inside the disengage range.");

            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(MapData.MapUid, Vector2.Zero));
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(intruder);
        });
        await RunTicks(10);
    }

    /// <summary>Puts a grid this far east of a gunship's centre of mass, where its zones are measured from and drawn around.</summary>
    private void PlaceFromGunship(EntityUid gunship, EntityUid grid, float distance)
    {
        var transform = Server.System<SharedTransformSystem>();
        var centre = transform.ToMapCoordinates(new EntityCoordinates(gunship, SEntMan.GetComponent<PhysicsComponent>(gunship).LocalCenter));
        transform.SetCoordinates(grid, new EntityCoordinates(MapData.MapUid, centre.Position + new Vector2(distance, 0f)));
    }
}
