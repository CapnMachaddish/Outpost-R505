#nullable enable
using Content.Server._WG.RoundSetup;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

/// <summary>Crew arrive in a pressurised room, whatever gas the hull is filled with.</summary>
[TestFixture]
[TestOf(typeof(WGSafeSpawnSystem))]
public sealed class WGSafeSpawnTest
{
    private static readonly ProtoId<VesselPrototype> NitrogenShip = "WFVrakritatat";

    private const int Picks = 50;

    /// <summary>Reports 2175 and 2184: the Vox ship holds only nitrogen, so crew were put in its airless salvage bay.</summary>
    [Test]
    public async Task NitrogenShipNeverSpawnsCrewInVacuum()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = em.System<SharedMapSystem>();
        var atmos = em.System<AtmosphereSystem>();
        var spawns = em.System<WGSafeSpawnSystem>();

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var mapId);
            var vessel = server.ProtoMan.Index(NitrogenShip);
            Assert.That(em.System<MapLoaderSystem>().TryLoadGrid(mapId, vessel.ShuttlePath, out var grid), Is.True);

            for (var i = 0; i < Picks; i++)
            {
                Assert.That(spawns.TryFindSafeFloor(grid!.Value, out var start), Is.True);
                var tile = maps.TileIndicesFor(grid.Value, start);
                var air = atmos.GetTileMixture(grid.Value.Owner, map, tile);
                Assert.That(air?.Pressure ?? 0f, Is.InRange(80f, 160f), $"Crew start {tile} is not pressurised.");
            }

            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
