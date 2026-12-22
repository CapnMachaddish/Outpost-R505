#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server._WG.Xenonids.Weeds;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Weeds;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Weeds on planet ground nobody is near are put away, and lie as they did once a player comes back.</summary>
[TestFixture]
[TestOf(typeof(XenoWeedsSystem))]
public sealed class XenoWeedsPutAwayTest
{
    /// <summary>
    /// A wild node keeps only itself and the weeds under a table while nobody is near, and has every tile back when a
    /// player is still out of sight. A hive's node keeps its weeds unless the server says otherwise.
    /// </summary>
    [Test]
    public async Task WildWeedsComeBackAsTheyWere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var hives = server.System<SharedXenoHiveSystem>();

        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        var hive = EntityUid.Invalid;
        var wildNode = EntityUid.Invalid;
        var hiveNode = EntityUid.Invalid;
        var wildTiles = new HashSet<Vector2i>();
        var hiveTiles = new HashSet<Vector2i>();
        var tableTile = new Vector2i(2, 2);

        HashSet<Vector2i> Laid(EntityUid node)
        {
            var grid = entities.GetComponent<MapGridComponent>(ground);
            var tiles = new HashSet<Vector2i>();
            foreach (var weeds in entities.GetComponent<XenoWeedsComponent>(node).Spread)
            {
                Assert.That(entities.GetComponent<XenoWeedsComponent>(weeds).Source, Is.EqualTo(node));
                var tile = maps.CoordinatesToTile(ground, grid, entities.GetComponent<TransformComponent>(weeds).Coordinates);
                Assert.That(tiles.Add(tile), Is.True, $"Two weeds lie on {tile}.");
            }

            return tiles;
        }

        try
        {
            await LayTiles(pair, ground, new Vector2i(-8, -8), new Vector2i(38, 8));
            await LayTiles(pair, ground, new Vector2i(-4, 46), new Vector2i(4, 54));
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGXenoCVars.WeedsPutAway, false);
                server.CfgMan.SetCVar(WGXenoCVars.WeedsPutAwaySeconds, 2f);
                hive = entities.Spawn("CMXenoHive", MapCoordinates.Nullspace);
                wildNode = entities.SpawnAttachedTo("XenoWeedsSource", new EntityCoordinates(ground, 0.5f, 0.5f));
                hiveNode = entities.SpawnAttachedTo("XenoWeedsSource", new EntityCoordinates(ground, 30.5f, 0.5f));
                hives.SetHive(hiveNode, hive);
            });

            await RunWorldSeconds(pair, 40f);
            await server.WaitAssertion(() =>
            {
                wildTiles = Laid(wildNode);
                hiveTiles = Laid(hiveNode);
                Assert.That(wildTiles, Does.Contain(tableTile), "The wild node never spread.");
                Assert.That(wildTiles, Has.Count.GreaterThan(20));
                Assert.That(hiveTiles, Has.Count.GreaterThan(20));

                entities.SpawnAttachedTo("Table", new EntityCoordinates(ground, tableTile.X + 0.5f, tableTile.Y + 0.5f));
                server.CfgMan.SetCVar(WGXenoCVars.WeedsPutAway, true);
            });

            await RunWorldSeconds(pair, 6f);
            await server.WaitAssertion(() =>
            {
                Assert.That(entities.EntityExists(wildNode), Is.True, "The node went with its weeds.");
                Assert.That(Laid(wildNode), Is.EquivalentTo(new[] { tableTile }), "Weeds nobody is near stayed, or went from under a table.");
                Assert.That(entities.GetComponent<WGXenoWeedNodeComponent>(wildNode).Tiles, Has.Count.EqualTo(wildTiles.Count - 1));
                Assert.That(Laid(hiveNode), Is.EquivalentTo(hiveTiles), "A hive's weeds were put away by default.");
                server.CfgMan.SetCVar(WGXenoCVars.WeedsPutAwayHives, true);
            });

            await RunWorldSeconds(pair, 6f);
            await server.WaitAssertion(() =>
                Assert.That(Laid(hiveNode), Is.Empty, "A hive's weeds stayed with wg.xeno_weeds_put_away_hives on."));

            await AttachViewer(pair, ground, new Vector2(0.5f, 50.5f));
            await RunWorldSeconds(pair, 8f);
            await server.WaitAssertion(() =>
            {
                Assert.That(Laid(wildNode), Is.EquivalentTo(wildTiles), "The wild node's weeds didn't come back as they were.");
                Assert.That(Laid(hiveNode), Is.EquivalentTo(hiveTiles), "The hive's weeds didn't come back as they were.");
                Assert.That(entities.GetComponent<WGXenoWeedNodeComponent>(wildNode).Tiles, Is.Empty);
                foreach (var weeds in entities.GetComponent<XenoWeedsComponent>(hiveNode).Spread)
                {
                    Assert.That(hives.FromSameHive(hiveNode, weeds), Is.True, "Weeds came back without their hive.");
                    Assert.That(entities.HasComponent<XenoWeedsSpreadingComponent>(weeds), Is.False, "Weeds came back spreading.");
                }
            });
        }
        finally
        {
            await Teardown(pair, layers);
            await server.WaitPost(() => entities.DeleteEntity(hive));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A wild drone's home has room for any number of nodes until the server sets a limit.</summary>
    [Test]
    public async Task NodeLimitCountsNodesRoundHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var work = server.System<MobHiveWorkSystem>();
            var node = entities.SpawnAttachedTo("XenoWeedsSource", map.GridCoords);
            Assert.That(work.HasRoomForNode(map.GridCoords, 12f), Is.True, "There is a limit by default.");

            server.CfgMan.SetCVar(WGXenoCVars.WildNodeLimit, 1);
            Assert.That(work.HasRoomForNode(map.GridCoords, 12f), Is.False, "A home at the limit has room.");

            server.CfgMan.SetCVar(WGXenoCVars.WildNodeLimit, 2);
            Assert.That(work.HasRoomForNode(map.GridCoords, 12f), Is.True, "A home below the limit has no room.");

            server.CfgMan.SetCVar(WGXenoCVars.WildNodeLimit, WGXenoCVars.WildNodeLimit.DefaultValue);
            entities.DeleteEntity(node);
        });

        await pair.CleanReturnAsync();
    }
}
