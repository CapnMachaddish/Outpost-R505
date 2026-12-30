#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server._WG.RadarMenu;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RadarMenu;

/// <summary>"Keep station" steers for a band round the target that clears both hulls, and ends when the contact is lost.</summary>
[TestFixture]
[TestOf(typeof(WGAutoDockSystem))]
public sealed class WGKeepStationTest
{
    [Test]
    public async Task HelmFollowsAtTheDistanceUntilTheContactIsLost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            entities.DeleteEntity(map.Grid);
            var maps = entities.System<SharedMapSystem>();
            var autopilot = entities.System<WGAutoDockSystem>();

            Entity<MapGridComponent> Hull(Vector2 at)
            {
                var grid = maps.CreateGridEntity(map.MapId);
                maps.SetTiles(grid.Owner, grid.Comp, new List<(Vector2i, Tile)>
                {
                    (new Vector2i(0, 0), new Tile(1)), (new Vector2i(0, 1), new Tile(1)), (new Vector2i(0, 2), new Tile(1)),
                });
                entities.EnsureComponent<ShuttleComponent>(grid.Owner);
                entities.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
                return grid;
            }

            var ship = Hull(Vector2.Zero);
            var target = Hull(new Vector2(800f, 0f));
            var console = entities.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(ship.Owner, new Vector2(0.5f, 2.5f)));
            entities.GetComponent<HTNComponent>(console).Enabled = false;
            entities.GetComponent<ApcPowerReceiverComponent>(console).NeedsPower = false;
            entities.GetComponent<ApcPowerReceiverComponent>(console).Powered = true;
            var helm = entities.GetComponent<ShuttleConsoleComponent>(console);

            Assert.That(autopilot.TryKeepStation((console, helm), ship.Owner, 100f, null), Is.False, "A ship can't follow itself.");
            Assert.That(autopilot.TryKeepStation((console, helm), target.Owner, 100f, null), Is.True);

            var station = entities.GetComponent<WGKeepStationComponent>(console);
            var steerer = entities.GetComponent<ShipSteererComponent>(console);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(steerer.Coordinates.EntityId, Is.EqualTo(target.Owner), "The course moves with the target.");
                Assert.That(steerer.Range - (steerer.RangeTolerance ?? 0f), Is.GreaterThan(80f), "The band clears both hulls.");
                Assert.That(steerer.Range, Is.LessThan(110f));
                Assert.That(steerer.LeadingEnabled, Is.True);
                Assert.That(autopilot.AdvanceStation(console, station), Is.Null, "It keeps following.");
            }

            // With nobody aboard it stops after a while.
            var manned = station.LastManned;
            station.LastManned = server.Timing.CurTime - WGAutoDockSystem.UnmannedTime;
            Assert.That(autopilot.AdvanceStation(console, station), Is.EqualTo("wg-radar-menu-station-unmanned"));
            station.LastManned = manned;

            // A target that goes off the radar can't be tailed.
            entities.System<SharedShuttleSystem>().AddIFFFlag(target.Owner, IFFFlags.Hide);
            Assert.That(autopilot.AdvanceStation(console, station), Is.EqualTo("wg-radar-menu-station-lost"));
        });

        await pair.CleanReturnAsync();
    }
}
