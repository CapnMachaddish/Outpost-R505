using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>Glass between air and vacuum vents when broken, tinted or not.</summary>
[TestFixture]
[TestOf(typeof(MobWindowCareSystem))]
public sealed class NumobWindowCareTest
{
    [TestCase("Window")]
    [TestCase("TintedWindow")]
    public async Task WindowToVacuumVentsTest(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var window = EntityUid.Invalid;

        // Air, the window, vacuum.
        await server.WaitPost(() =>
        {
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= 2; x++)
            {
                tiles.Add((new Vector2i(x, 0), map.Tile.Tile));
            }

            server.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);
            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
            window = entMan.SpawnAttachedTo(proto, new EntityCoordinates(map.Grid, new Vector2(1.5f, 0.5f)));
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            // Filled and checked in one tick, before atmos spreads it.
            var air = server.System<AtmosphereSystem>().GetTileMixture(map.Grid.Owner, null, Vector2i.Zero, true)!;
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
            air.Temperature = Atmospherics.T20C;
            Assert.That(server.System<MobWindowCareSystem>().IsVentingWindow(window), Is.True,
                $"{proto} between air and vacuum does not count as venting");
        });

        await pair.CleanReturnAsync();
    }
}
