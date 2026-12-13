#nullable enable
using System;
using Content.Server._WG.EntityCensus;
using Content.Shared._NF.Shipyard.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.EntityCensus;

/// <summary>The census counts what is on grids in space nobody has been near, and stops when someone comes.</summary>
[TestFixture]
[TestOf(typeof(WGIdleGridSystem))]
public sealed class IdleGridTest
{
    private const string Prototype = "CrowbarRed";
    private const int Ship = (int) WGCensusKind.PlayerShip;

    [Test]
    public async Task CountsGridsLeftAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var census = entMan.System<WGEntityCensusSystem>();
        var idle = entMan.System<WGIdleGridSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        EntityUid ship = default;
        await server.WaitAssertion(() =>
        {
            var made = maps.CreateGridEntity(map.MapId);
            ship = made.Owner;
            maps.SetTile(ship, made.Comp, Vector2i.Zero, map.Tile.Tile);
            entMan.AddComponent<ShuttleDeedComponent>(ship);
            for (var i = 0; i < 3; i++)
            {
                entMan.SpawnEntity(Prototype, new EntityCoordinates(ship, 0.5f, 0.5f));
            }

            Assert.That(census.TakeNow().Idle[0, Ship], Is.Zero, "A grid just made isn't idle.");

            idle.SetAttended(ship, timing.CurTime - TimeSpan.FromMinutes(6));
            var five = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(five.Idle[0, Ship], Is.EqualTo(4), "The ship and the three things on it.");
                Assert.That(five.Idle[1, Ship], Is.Zero);
            });

            idle.SetAttended(ship, timing.CurTime - TimeSpan.FromMinutes(16));
            Assert.That(census.TakeNow().Idle[1, Ship], Is.EqualTo(4));

            var body = entMan.SpawnEntity("MobMouse", new MapCoordinates(50f, 0f, map.MapId));
            server.PlayerMan.SetAttachedEntity(session, body);
        });

        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(census.TakeNow().Idle[0, Ship], Is.Zero, "A ship with a player 50 m off isn't idle.");
            server.PlayerMan.SetAttachedEntity(session, null);
            entMan.DeleteEntity(ship);
        });

        await pair.CleanReturnAsync();
    }
}
