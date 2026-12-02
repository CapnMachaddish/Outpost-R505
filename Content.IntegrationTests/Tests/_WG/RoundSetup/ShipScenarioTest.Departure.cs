using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server.Station.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class ShipScenarioTest
{
    /// <summary>A faction base start skips spawning stations without job slots and leaves no stray hull behind.</summary>
    [Test]
    public async Task FactionBaseStartSkipsStationsWithoutJobs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        await StartEmptyRound(pair, initializeServices: false);
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var ships = server.System<WGShipScenarioSystem>();
            var vessel = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<VesselPrototype>()
                .FirstOrDefault(v => !v.Abstract && ships.IsVesselAvailable(v.ID, WGCrewFaction.TSF));
            Assert.That(vessel, Is.Not.Null, "TSF needs at least one available vessel.");

            // Like a planet-city outpost: it spawns players but has no job list.
            var outpost = em.SpawnEntity(null, MapCoordinates.Nullspace);
            em.EnsureComponent<StationDataComponent>(outpost);
            em.EnsureComponent<StationSpawningComponent>(outpost);
            Assert.That(em.HasComponent<StationJobsComponent>(outpost), Is.False);

            var grids = em.Count<MapGridComponent>();
            var prepared = false;
            Assert.DoesNotThrow(() => prepared = ships.TryPrepare(19130, vessel!.ID, out _, out _,
                WGShipStartLocation.FactionBase, WGCrewFaction.TSF));
            if (prepared)
                ships.Rollback(19130);
            Assert.That(em.Count<MapGridComponent>(), Is.EqualTo(grids), "A failed or rolled back start must not leave its hull.");
            em.DeleteEntity(outpost);
        });
        await ReturnToLobby(pair);
        await pair.CleanReturnAsync();
    }
}
