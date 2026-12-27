#nullable enable
using System.Numerics;
using Content.Server.Atmos.Consoles;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos.Components;
using Content.Shared.Power;
using Robust.Server.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A split grid's cables and pipes are mapped only once a console stands on it, and then all of them.</summary>
[TestFixture]
[TestOf(typeof(PowerMonitoringConsoleSystem))]
[TestOf(typeof(AtmosMonitoringConsoleSystem))]
public sealed class WGSplitConsoleMapTest
{
    private const string Cable = "CableApcExtension";
    private const string Pipe = "GasPipeStraight";
    private const string PowerConsole = "ComputerPowerMonitoring";
    private const string AtmosConsole = "ComputerAtmosMonitoring";
    private const int Length = 32;

    [Test]
    public async Task ASplitGridIsMappedWhenAConsoleArrives()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        EntityCoordinates At(int x) => new(grid, new Vector2(x + 0.5f, 0.5f));

        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < Length; x++)
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            // Two of each, too far apart to share a chunk.
            foreach (var x in new[] { 0, 16 })
            {
                entMan.SpawnAttachedTo(Cable, At(x));
                entMan.SpawnAttachedTo(Pipe, At(x));
            }
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Split(entMan, grid);
            Assert.That(entMan.System<PowerMonitoringConsoleSystem>().WGHasCableMap(grid), Is.False, "Cables were mapped with no console to show them.");
            Assert.That(entMan.System<AtmosMonitoringConsoleSystem>().WGHasPipeMap(grid), Is.False, "Pipes were mapped with no console to show them.");

            // Built after the split, so it is the one change the pipe map hears of.
            entMan.SpawnAttachedTo(Pipe, At(28));
        });
        await pair.RunTicksSync(10);

        EntityUid power = default, atmos = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<AtmosMonitoringConsoleSystem>().WGHasPipeMap(grid), Is.False, "One new pipe started a map without the others.");
            power = entMan.SpawnAttachedTo(PowerConsole, At(8));
            atmos = entMan.SpawnAttachedTo(AtmosConsole, At(10));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            AssertMapped(entMan, power, atmos);
            Split(entMan, grid);
            AssertMapped(entMan, power, atmos);
        });

        await pair.CleanReturnAsync();
    }

    private static void Split(IEntityManager entMan, EntityUid grid)
    {
        var ev = new GridSplitEvent(Array.Empty<EntityUid>(), grid);
        entMan.EventBus.RaiseLocalEvent(grid, ref ev, true);
    }

    private static void AssertMapped(IEntityManager entMan, EntityUid power, EntityUid atmos)
    {
        var cables = entMan.GetComponent<PowerMonitoringCableNetworksComponent>(power).AllChunks;
        var pipes = entMan.GetComponent<AtmosMonitoringConsoleComponent>(atmos).AtmosPipeChunks;
        Assert.That(cables, Has.Count.EqualTo(2), "The power console doesn't show both cables.");
        Assert.That(pipes, Has.Count.EqualTo(3), "The atmos console doesn't show all three pipes.");
    }
}
