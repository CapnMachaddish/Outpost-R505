#nullable enable
using System;
using Content.Server._Mono.Cleanup;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>Grid cleanup spares a deeded ship while an owner is in the round, and takes it once none is.</summary>
[TestFixture]
[TestOf(typeof(GridCleanupSystem))]
public sealed class GridCleanupOwnerTest
{
    private const string Mob = "MobMouse";

    [Test]
    public async Task ConnectedOwnerKeepsTheShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var away = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        await server.WaitAssertion(() =>
        {
            var wreck = CreateHull(entMan, map);
            Assert.That(GetsCleaned(server, wreck), Is.True, "A hull with no deed should go, or this test shows nothing.");

            var ship = CreateHull(entMan, map);
            entMan.AddComponent<ShuttleDeedComponent>(ship);
            entMan.AddComponent<ShipOwnershipComponent>(ship).OwnerUserId = session.UserId;

            var before = session.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(session, null);
            var cleanup = entMan.System<GridCleanupSystem>();
            Assert.That(cleanup.WGShouldEntityCleanup(ship), Is.False);
            var state = entMan.GetComponent<GridCleanupGridComponent>(ship);
            Assert.That(state.CleanupAccumulator, Is.GreaterThan(TimeSpan.Zero), "The wait should run with no owner about.");

            var body = entMan.SpawnEntity(Mob, away.MapCoords);
            server.PlayerMan.SetAttachedEntity(session, body);
            Assert.That(cleanup.WGShouldEntityCleanup(ship), Is.False);
            Assert.That(state.CleanupAccumulator, Is.EqualTo(TimeSpan.Zero), "An owner should start the wait over.");
            Assert.That(GetsCleaned(server, ship), Is.False, "A connected owner's ship was cleaned up.");

            // In the lobby there is no body, and nothing is left of the owner in the round.
            server.PlayerMan.SetAttachedEntity(session, null);
            Assert.That(state.CleanupAccumulator, Is.EqualTo(TimeSpan.Zero), "Time the owner was around should not count.");
            Assert.That(GetsCleaned(server, ship), Is.True, "An abandoned ship should still go.");

            server.PlayerMan.SetAttachedEntity(session, before);
            entMan.DeleteEntity(body);
            entMan.DeleteEntity(ship);
            entMan.DeleteEntity(wreck);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisconnectedOwnerKeepsTheShipWhileAlive()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var away = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        EntityUid ship = default;
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            ship = CreateHull(entMan, map);
            entMan.AddComponent<ShuttleDeedComponent>(ship);
            entMan.AddComponent<ShipOwnershipComponent>(ship).OwnerUserId = session.UserId;
            body = entMan.SpawnEntity(Mob, away.MapCoords);
            minds.TransferTo(minds.CreateMind(session.UserId), body);
        });

        await pair.RunTicksSync(5);
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IClientNetManager>().ClientDisconnect("test"));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.Status, Is.EqualTo(SessionStatus.Disconnected));
            Assert.That(GetsCleaned(server, ship), Is.False, "A sleeping owner's ship was cleaned up.");

            entMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(GetsCleaned(server, ship), Is.True, "A dead, disconnected owner's ship should still go.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A worthless, unpowered hull with its IFF label hidden, big enough for the full wait and distance.</summary>
    private static EntityUid CreateHull(IEntityManager entMan, TestMapData map)
    {
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 4; x++)
        {
            for (var y = 0; y < 4; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        entMan.EnsureComponent<IFFComponent>(grid.Owner);
        entMan.System<ShuttleSystem>().AddIFFFlag(grid.Owner, IFFFlags.HideLabel);
        return grid.Owner;
    }

    /// <summary>Whether cleanup takes the grid within the wait and two checks more.</summary>
    private static bool GetsCleaned(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid)
    {
        var cleanup = server.EntMan.System<GridCleanupSystem>();
        var checks = (int) (server.CfgMan.GetCVar(MonoCVars.GridCleanupDuration) / 300f) + 2;
        for (var i = 0; i < checks; i++)
        {
            if (cleanup.WGShouldEntityCleanup(grid))
                return true;
        }

        return false;
    }
}
