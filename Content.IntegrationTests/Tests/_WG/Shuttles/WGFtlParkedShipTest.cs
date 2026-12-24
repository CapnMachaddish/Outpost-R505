#nullable enable annotations

using System.Collections.Generic;
using System.Numerics;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>A ship docked at a station doesn't stop another's jump; the same ship cast off does.</summary>
[TestFixture]
public sealed class WGFtlParkedShipTest
{
    [Test]
    public async Task ParkedShipsDontBlockAJump()
    {
        // The accepted request starts an FTL jump, which leaves a hyperspace map behind.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        var docking = entities.System<DockingSystem>();
        EntityUid console = default, actor = default, stationPort = default, shipPort = default;

        EntityUid SpawnPowered(string id, EntityCoordinates coords)
        {
            var uid = entities.SpawnAttachedTo(id, coords);
            var power = entities.GetComponent<ApcPowerReceiverComponent>(uid);
            power.NeedsPower = false;
            power.Powered = true;
            return uid;
        }

        EntityUid MakeGrid(Vector2 at, out EntityUid port)
        {
            var maps = entities.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTiles(grid.Owner, grid.Comp, new List<(Vector2i, Tile)>
            {
                (new Vector2i(0, 0), new Tile(1)), (new Vector2i(1, 0), new Tile(1)),
                (new Vector2i(0, 1), new Tile(1)), (new Vector2i(1, 1), new Tile(1)),
            });
            entities.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
            port = entities.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f)));
            return grid.Owner;
        }

        void RequestJump() => entities.System<SharedUserInterfaceSystem>().RaiseUiMessage(console, ShuttleConsoleUiKey.Key,
            new ShuttleConsoleFTLPositionMessage
            {
                Coordinates = new MapCoordinates(new Vector2(200, 0), map.MapId),
                Angle = Angle.Zero,
                Actor = actor,
            });

        void Dock() => docking.Dock((stationPort, entities.GetComponent<DockingComponent>(stationPort)),
            (shipPort, entities.GetComponent<DockingComponent>(shipPort)));

        await pair.Server.WaitPost(() =>
        {
            console = SpawnPowered("ComputerShuttle", map.GridCoords);
            SpawnPowered("MachineFTLDrive", map.GridCoords);
            actor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            // Within some 15 m, where even a grid this small blocks.
            var station = MakeGrid(new Vector2(-12, 6), out stationPort);
            entities.EnsureComponent<BecomesStationComponent>(station);
            var ship = MakeGrid(new Vector2(-12, 0), out shipPort);
            SpawnPowered("ComputerShuttle", new EntityCoordinates(ship, new Vector2(1.5f, 0.5f)));
            Dock();
        });
        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            entities.System<SharedUserInterfaceSystem>().OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            docking.Undock((shipPort, entities.GetComponent<DockingComponent>(shipPort)));
            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(map.Grid.Owner), Is.False, "A ship flying close by must stop the jump.");

            Dock();
            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(map.Grid.Owner), Is.True, "A ship docked at a station must not stop the jump.");
        });
        await pair.CleanReturnAsync();
    }
}
