using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Mind;
using Content.Shared.Station.Components;
using System.Linq;
using System.Collections.Generic;
using Content.Server._WG.EntityCensus;
using Content.Server._WG.NpcCrew.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.EntityCensus;

/// <summary>Checks the census files entities by place and prototype and reports what came and went between counts.</summary>
[TestFixture]
[TestOf(typeof(WGEntityCensusSystem))]
public sealed class EntityCensusTest
{
    private const string Prototype = "CrowbarRed";

    [Test]
    public async Task CountsPlacesPrototypesAndFlow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var meta = server.System<MetaDataSystem>();
        var census = server.System<WGEntityCensusSystem>();
        var map = await pair.CreateTestMap();

        var spawned = new List<EntityUid>();
        EntityUid grid = default;
        await server.WaitAssertion(() =>
        {
            var before = census.TakeNow();

            var made = maps.CreateGridEntity(map.MapId);
            grid = made.Owner;
            maps.SetTile(grid, made.Comp, Vector2i.Zero, map.Tile.Tile);
            for (var i = 0; i < 6; i++)
            {
                spawned.Add(entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(grid, 0.5f, 0.5f)));
            }

            meta.SetEntityPaused(spawned[0], true);
            var loose = entMan.Spawn(Prototype, new MapCoordinates(500f, 500f, map.MapId));
            spawned.Add(loose);

            var after = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(after.Total, Is.EqualTo(entMan.EntityCount));
                Assert.That(after.Prototypes.GetValueOrDefault(Prototype) - before.Prototypes.GetValueOrDefault(Prototype),
                    Is.EqualTo(7));
                Assert.That(after.Kinds[(int) WGCensusKind.OtherGrid] - before.Kinds[(int) WGCensusKind.OtherGrid],
                    Is.EqualTo(7), "The grid and the six on it.");
                Assert.That(after.Paused[(int) WGCensusKind.OtherGrid] - before.Paused[(int) WGCensusKind.OtherGrid],
                    Is.EqualTo(1));
                Assert.That(after.Kinds[(int) WGCensusKind.Space] - before.Kinds[(int) WGCensusKind.Space],
                    Is.EqualTo(1));
                Assert.That(after.GridCounts[grid], Is.EqualTo(7));
                Assert.That(after.Spawned.GetValueOrDefault(Prototype), Is.EqualTo(7));
            });
        });

        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(spawned[1]);
            entMan.DeleteEntity(spawned[2]);
            entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(grid, 0.5f, 0.5f));
            // One that comes and goes between two counts still counts both ways.
            entMan.DeleteEntity(entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(grid, 0.5f, 0.5f)));

            var flow = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(flow.Deleted.GetValueOrDefault(Prototype), Is.EqualTo(3));
                Assert.That(flow.Spawned.GetValueOrDefault(Prototype), Is.EqualTo(2));
            });

            entMan.DeleteEntity(grid);
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>
    /// A bought ship, which is also its own station, is counted as a player ship, and an entity made without a
    /// prototype is named by its components.
    /// </summary>
    [Test]
    public async Task OwnedShipsAndPrototypelessEntitiesAreNamed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var census = server.System<WGEntityCensusSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var before = census.TakeNow();

            var ship = maps.CreateGridEntity(map.MapId);
            maps.SetTile(ship.Owner, ship.Comp, Vector2i.Zero, map.Tile.Tile);
            entMan.AddComponent<ShuttleDeedComponent>(ship.Owner);
            entMan.AddComponent<StationMemberComponent>(ship.Owner);
            entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(ship.Owner, 0.5f, 0.5f));

            var station = maps.CreateGridEntity(map.MapId);
            maps.SetTile(station.Owner, station.Comp, Vector2i.Zero, map.Tile.Tile);
            entMan.AddComponent<StationMemberComponent>(station.Owner);
            entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(station.Owner, 0.5f, 0.5f));

            var after = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(after.Kinds[(int) WGCensusKind.PlayerShip] - before.Kinds[(int) WGCensusKind.PlayerShip],
                    Is.EqualTo(2), "The bought ship and what is on it.");
                Assert.That(after.Kinds[(int) WGCensusKind.Station] - before.Kinds[(int) WGCensusKind.Station],
                    Is.EqualTo(2), "The station and what is on it.");
                Assert.That(after.Prototypes.Keys.Any(k => k.StartsWith("(none: ") && k.Contains("MapGrid")), Is.True,
                    $"A grid has no prototype and should be named for what it is: {string.Join(", ", after.Prototypes.Keys.Where(k => k.StartsWith("(none")))}");
                Assert.That(after.Spawned.Keys.Any(k => k.StartsWith("(none: ") && k.Contains("MapGrid")), Is.True,
                    $"A grid made since the last count is not named in what spawned: {string.Join(", ", after.Spawned.Keys)}");
            });

            entMan.DeleteEntity(ship.Owner);
            entMan.DeleteEntity(station.Owner);
            var gone = census.TakeNow();
            Assert.That(gone.Deleted.Keys.Any(k => k.StartsWith("(none: ") && k.Contains("MapGrid")), Is.True,
                "A deleted grid was counted under a bare (none).");

            // One that becomes what it is after it is made is named the same way in both tables of one count.
            var mind = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.AddComponent<MindComponent>(mind);
            var named = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(named.Prototypes.GetValueOrDefault("(none: Mind)") - gone.Prototypes.GetValueOrDefault("(none: Mind)"),
                    Is.EqualTo(1), "The live table does not name it for what it became.");
                Assert.That(named.Spawned.GetValueOrDefault("(none: Mind)"), Is.EqualTo(1), "The spawn table names it otherwise.");
            });

            // Made and deleted between counts: counted once each way, under one name.
            var brief = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.AddComponent<MindComponent>(brief);
            entMan.DeleteEntity(brief);
            var flow = census.TakeNow();
            Assert.That(flow.Spawned.Where(p => p.Key.StartsWith("(none")).Sum(p => p.Value), Is.EqualTo(1));
            Assert.That(flow.Deleted.Where(p => p.Key.StartsWith("(none")).Sum(p => p.Value), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A map's own ground is the planet, a grid standing on it is filed by what it is and as on a planet, and the map's
    /// count holds both with what is paused.
    /// </summary>
    [Test]
    public async Task GridsOnAPlanetAreCountedApartFromItsGround()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var meta = server.System<MetaDataSystem>();
        var census = server.System<WGEntityCensusSystem>();
        var testMap = await pair.CreateTestMap();
        EntityUid ground = default;

        await server.WaitAssertion(() =>
        {
            var before = census.TakeNow();
            int Added(WGCensus after, WGCensusKind kind) => after.Kinds[(int) kind] - before.Kinds[(int) kind];

            ground = maps.CreateMap(out var mapId);
            meta.SetEntityName(ground, "Census World");
            var terrain = entMan.EnsureComponent<MapGridComponent>(ground);
            maps.SetTile(ground, terrain, Vector2i.Zero, testMap.Tile.Tile);
            var rock = entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(ground, 0.5f, 0.5f));
            meta.SetEntityPaused(rock, true);

            EntityUid Land(float x)
            {
                var hull = maps.CreateGridEntity(mapId);
                maps.SetTile(hull.Owner, hull.Comp, Vector2i.Zero, testMap.Tile.Tile);
                server.System<SharedTransformSystem>().SetCoordinates(hull.Owner, new EntityCoordinates(ground, x, 0f));
                entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(hull.Owner, 0.5f, 0.5f));
                return hull.Owner;
            }

            var ship = Land(20f);
            entMan.AddComponent<ShuttleDeedComponent>(ship);
            var npc = Land(40f);
            entMan.AddComponent<WGCrewShipProfileComponent>(npc);
            var wreck = Land(60f);

            var after = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(wreck).ParentUid, Is.EqualTo(ground), "Precondition: the hulls stand on the ground.");
                Assert.That(Added(after, WGCensusKind.Planet), Is.EqualTo(2), "The ground and what lies on it.");
                Assert.That(Added(after, WGCensusKind.PlayerShipOnPlanet), Is.EqualTo(2), "The landed ship and what is on it.");
                Assert.That(Added(after, WGCensusKind.NpcShipOnPlanet), Is.EqualTo(2), "The landed NPC ship and what is on it.");
                Assert.That(Added(after, WGCensusKind.OtherGridOnPlanet), Is.EqualTo(2), "The wreck and what is on it.");
                Assert.That(Added(after, WGCensusKind.PlayerShip), Is.Zero, "A landed ship was counted as one in space.");
                Assert.That(after.MapCounts[mapId], Is.EqualTo(8), "The map holds its ground and the hulls on it.");
                Assert.That(after.MapPaused[mapId], Is.EqualTo(1));
                Assert.That(after.MapCounts.Values.Sum(), Is.EqualTo(after.Total));
            });

            entMan.DeleteEntity(ground);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The counts kept as entities come and go are what a walk over them finds.</summary>
    [Test]
    public async Task KeptCountsMatchAWalk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var census = server.System<WGEntityCensusSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            var kept = new List<EntityUid>();
            for (var i = 0; i < 5; i++)
            {
                kept.Add(entMan.SpawnAttachedTo(Prototype, new EntityCoordinates(grid.Owner, 0.5f, 0.5f)));
            }

            var mind = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.AddComponent<MindComponent>(mind);
            entMan.DeleteEntity(kept[0]);
            entMan.DeleteEntity(entMan.Spawn(null, MapCoordinates.Nullspace));
            AssertMatches(entMan, census);

            entMan.DeleteEntity(grid.Owner);
            entMan.DeleteEntity(mind);
            AssertMatches(entMan, census);
        });

        await pair.CleanReturnAsync();
    }

    // Those made without a prototype are named by what they have, so here they are only added up.
    private static void AssertMatches(IEntityManager entMan, WGEntityCensusSystem census)
    {
        const string unnamed = "(none";
        var walked = entMan.GetEntities()
            .GroupBy(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? unnamed)
            .ToDictionary(group => group.Key, group => group.Count());
        var counts = census.TakeNow().Prototypes
            .GroupBy(pair => pair.Key.StartsWith(unnamed) ? unnamed : pair.Key)
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.Value));
        var wrong = walked.Keys.Union(counts.Keys)
            .Where(id => walked.GetValueOrDefault(id) != counts.GetValueOrDefault(id))
            .Select(id => $"{id}: walked {walked.GetValueOrDefault(id)}, kept {counts.GetValueOrDefault(id)}");
        Assert.That(wrong, Is.Empty);
    }
}
