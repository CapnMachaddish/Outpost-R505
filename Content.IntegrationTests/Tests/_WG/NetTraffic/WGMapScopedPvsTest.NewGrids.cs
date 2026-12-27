using Content.Server._WG.NetTraffic;
using Content.Shared._WG.NetTraffic;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NetTraffic;

public sealed partial class WGMapScopedPvsTest
{
    /// <summary>A new grid is scoped on the next tick, not left going to everyone until the next full walk.</summary>
    [Test]
    public async Task NewGridsAreScopedAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var scoped = server.System<WGMapScopedPvsSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => server.CfgMan.SetCVar(NetTrafficCVars.MapScopedGrids, true));
        await pair.RunTicksSync(10);

        try
        {
            for (var i = 0; i < 6; i++)
            {
                EntityUid grid = default;
                await server.WaitPost(() =>
                {
                    var created = maps.CreateGridEntity(map.MapId);
                    maps.SetTile(created, created.Comp, new Vector2i(20 * (i + 1), 40), map.Tile.Tile);
                    grid = created.Owner;
                });
                await pair.RunTicksSync(1);
                await server.WaitAssertion(() => Assert.That(scoped.IsScoped(grid), $"grid {i} was not scoped on the next tick"));
            }
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(NetTrafficCVars.MapScopedGrids, false));
            await pair.RunTicksSync(10);
        }

        await pair.CleanReturnAsync();
    }
}
