#nullable enable annotations

using System.Collections.Generic;
using System.Numerics;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Shuttles;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>Checks the server tells the helm about the ship's FTL drive, keeps that current, and still refuses a jump without one.</summary>
[TestFixture]
public sealed class WGFtlDriveTest
{
    private const string Drive = "MachineFTLDrive";

    [Test]
    public async Task StatusFollowsTheTestTheJumpUses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var shuttles = entities.System<ShuttleSystem>();
            var grid = map.Grid.Owner;

            void AssertStatus(WGFtlDriveStatus expected)
            {
                Assert.That(shuttles.GetFtlDriveStatus(grid), Is.EqualTo(expected));
                Assert.That(shuttles.GetFTLRange(grid) > 0, Is.EqualTo(expected == WGFtlDriveStatus.Ready),
                    "Only a ship the page calls ready has any FTL range to jump with.");
            }

            AssertStatus(WGFtlDriveStatus.Missing);

            var first = entities.SpawnAttachedTo(Drive, map.GridCoords);
            var firstPower = entities.GetComponent<ApcPowerReceiverComponent>(first);
            firstPower.Powered = false;
            AssertStatus(WGFtlDriveStatus.Unpowered);

            firstPower.Powered = true;
            AssertStatus(WGFtlDriveStatus.Ready);

            var second = entities.SpawnAttachedTo(Drive, map.GridCoords);
            var secondPower = entities.GetComponent<ApcPowerReceiverComponent>(second);
            secondPower.Powered = false;
            AssertStatus(WGFtlDriveStatus.Ready);

            firstPower.Powered = false;
            AssertStatus(WGFtlDriveStatus.Unpowered);

            secondPower.Powered = true;
            AssertStatus(WGFtlDriveStatus.Ready);

            entities.DeleteEntity(first);
            entities.DeleteEntity(second);
            AssertStatus(WGFtlDriveStatus.Missing);

            var elsewhere = entities.SpawnAttachedTo(Drive, other.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(elsewhere).Powered = true;
            AssertStatus(WGFtlDriveStatus.Missing);
            entities.DeleteEntity(elsewhere);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OpenHelmsAreUpdatedWhenTheDriveChanges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var helms = entities.System<ShuttleConsoleSystem>();
            var ui = entities.System<SharedUserInterfaceSystem>();
            var console = entities.SpawnAttachedTo("ComputerShuttle", map.GridCoords);
            var actor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            WGFtlDriveStatus Reported()
            {
                Assert.That(ui.TryGetUiState<ShuttleBoundUserInterfaceState>(console, ShuttleConsoleUiKey.Key, out var state), Is.True);
                return state!.MapState.FtlDrive;
            }

            // A helm only holds a state while someone has it open.
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            Assert.That(Reported(), Is.EqualTo(WGFtlDriveStatus.Missing), "A ship with no drive reports none.");
            ui.CloseUi(console, ShuttleConsoleUiKey.Key, actor);

            var drive = entities.SpawnAttachedTo(Drive, map.GridCoords);
            var power = entities.GetComponent<ApcPowerReceiverComponent>(drive);
            power.Powered = false;
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            Assert.That(Reported(), Is.EqualTo(WGFtlDriveStatus.Unpowered),
                "Opening the helm must not show a snapshot older than the drive.");

            power.Powered = true;
            helms.Update(0.3f);
            Assert.That(Reported(), Is.EqualTo(WGFtlDriveStatus.Ready), "Power returning reaches an open helm.");

            power.Powered = false;
            helms.Update(0.3f);
            Assert.That(Reported(), Is.EqualTo(WGFtlDriveStatus.Unpowered), "Power failing reaches an open helm.");

            entities.DeleteEntity(drive);
            helms.Update(0.3f);
            Assert.That(Reported(), Is.EqualTo(WGFtlDriveStatus.Missing), "A drive removed from the ship reaches an open helm.");

            drive = entities.SpawnAttachedTo(Drive, map.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(drive).Powered = true;
            helms.Update(0.3f);
            Assert.That(Reported(), Is.EqualTo(WGFtlDriveStatus.Ready), "A drive built on the ship reaches an open helm.");

            ui.CloseUi(console, ShuttleConsoleUiKey.Key, actor);
            entities.DeleteEntity(drive);
            entities.DeleteEntity(console);
            entities.DeleteEntity(actor);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JumpRequestsWithoutAWorkingDriveAreRefused()
    {
        // The accepted request starts an FTL jump, which leaves a hyperspace map behind.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var ui = entities.System<SharedUserInterfaceSystem>();
            var console = entities.SpawnAttachedTo("ComputerShuttle", map.GridCoords);
            var actor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var grid = map.Grid.Owner;
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);

            // A modified client can send the request whatever the page allows.
            void RequestJump() => ui.RaiseUiMessage(console, ShuttleConsoleUiKey.Key, new ShuttleConsoleFTLPositionMessage
            {
                Coordinates = new MapCoordinates(new Vector2(200, 0), map.MapId),
                Angle = Angle.Zero,
                Actor = actor,
            });

            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(grid), Is.False, "A ship with no drive must not jump.");

            var drive = entities.SpawnAttachedTo(Drive, map.GridCoords);
            var power = entities.GetComponent<ApcPowerReceiverComponent>(drive);
            power.Powered = false;
            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(grid), Is.False, "A ship with an unpowered drive must not jump.");

            power.Powered = true;
            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(grid), Is.True,
                "The same request must start a jump once the drive works, or the refusals above prove nothing.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A ship under the mass threshold stops a jump only from close by, however near its own helm is to it.</summary>
    [Test]
    public async Task SmallShipsBlockAJumpOnlyFromCloseBy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        var xform = entities.System<SharedTransformSystem>();
        EntityUid console = default, actor = default, other = default;

        EntityUid SpawnPowered(string id, EntityCoordinates coords)
        {
            var uid = entities.SpawnAttachedTo(id, coords);
            var power = entities.GetComponent<ApcPowerReceiverComponent>(uid);
            power.NeedsPower = false;
            power.Powered = true;
            return uid;
        }

        void RequestJump() => entities.System<SharedUserInterfaceSystem>().RaiseUiMessage(console, ShuttleConsoleUiKey.Key,
            new ShuttleConsoleFTLPositionMessage
            {
                Coordinates = new MapCoordinates(new Vector2(200, 0), map.MapId),
                Angle = Angle.Zero,
                Actor = actor,
            });

        await pair.Server.WaitPost(() =>
        {
            console = SpawnPowered("ComputerShuttle", map.GridCoords);
            SpawnPowered(Drive, map.GridCoords);
            actor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            // Four tiles, about 2 mass: it blocks within some 30 m of the 1536 m a big ship does.
            var maps = entities.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            other = grid.Owner;
            maps.SetTiles(grid.Owner, grid.Comp, new List<(Vector2i, Tile)>
            {
                (new Vector2i(0, 0), new Tile(1)), (new Vector2i(1, 0), new Tile(1)),
                (new Vector2i(0, 1), new Tile(1)), (new Vector2i(1, 1), new Tile(1)),
            });
            SpawnPowered("ComputerShuttle", new EntityCoordinates(other, new Vector2(0.5f, 0.5f)));
            xform.SetWorldPosition(other, new Vector2(-15, 0));
        });
        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            entities.System<SharedUserInterfaceSystem>().OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(map.Grid.Owner), Is.False, "A small ship close by must stop the jump.");
            xform.SetWorldPosition(other, new Vector2(-500, 0));
        });
        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            RequestJump();
            Assert.That(entities.HasComponent<FTLComponent>(map.Grid.Owner), Is.True, "A small ship far off must not stop the jump.");
        });
        await pair.CleanReturnAsync();
    }
}
