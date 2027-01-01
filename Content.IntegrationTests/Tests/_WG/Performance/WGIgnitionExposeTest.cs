#nullable enable
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.IgnitionSource;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A lit ignition source still lights the plasma on its tile now that it exposes once per atmos step.</summary>
[TestFixture]
[TestOf(typeof(IgnitionSourceSystem))]
public sealed class WGIgnitionExposeTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGIgnitionExposeDummy
  components:
  - type: IgnitionSource
    temperature: 700
    ignited: false
";

    [Test]
    public async Task LitSourceIgnitesPlasmaTile()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = entMan.System<AtmosphereSystem>();
        var ignition = entMan.System<IgnitionSourceSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var centre = Vector2i.Zero;

        // A sealed 3x3 room, so nothing vents while the test watches.
        await server.WaitPost(() =>
        {
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
            {
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                if (Math.Abs(x) == 2 || Math.Abs(y) == 2)
                    entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
            entMan.EnsureComponent<GasTileOverlayComponent>(grid);
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                var air = atmos.GetTileMixture(grid, null, new Vector2i(x, y), true);
                Assert.That(air, Is.Not.Null, "the room has no tile air to fill.");
                Assert.That(air!.Immutable, Is.False, "the room's tile air is the map's.");
                air.Clear();
                air.Temperature = Atmospherics.T20C;
                air.AdjustMoles(Gas.Oxygen, 40f);
                air.AdjustMoles(Gas.Plasma, 40f);
            }
        });

        EntityUid source = default;
        await server.WaitPost(() =>
            source = entMan.SpawnAttachedTo("WGIgnitionExposeDummy", new EntityCoordinates(grid, centre.X + 0.5f, centre.Y + 0.5f)));

        // Unlit, the plasma stays cold: any hotspot below comes from the source.
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
            Assert.That(atmos.IsHotspotActive(grid, centre), Is.False, "the plasma lit without a source."));

        await server.WaitPost(() => ignition.SetIgnited(source));

        var lit = false;
        for (var tick = 0; tick < 30 && !lit; tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => lit = atmos.IsHotspotActive(grid, centre));
        }

        Assert.That(lit, Is.True, "a lit ignition source did not light the plasma on its tile.");

        await server.WaitPost(() => entMan.DeleteEntity(grid));
        await pair.CleanReturnAsync();
    }
}
