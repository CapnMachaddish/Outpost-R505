using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._DV.Planet;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server._WG.Shapes;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server.Decals;
using Content.Server.Parallax;
using Content.Shared._DV.Planet;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>The land of a home: a piece of a planet with the outline of a shape, and a plain core in its middle.</summary>
public sealed partial class WGDenHomeSource : WGShardSource
{
    private const int ChunkSize = 8;

    [DataField(required: true)]
    public ProtoId<PlanetPrototype> Planet;

    /// <summary>Tiles from the middle to the edge of the core.</summary>
    [DataField]
    public int Core = 18;

    /// <summary>What ways over gaps in the land are made of.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Pass = "FloorDirt";

    /// <summary>What is there from the start, by tiles from the middle.</summary>
    [DataField]
    public List<WGDenSiteThing> Start = new();

    public override IEnumerable<EntityUid> Make(IEntityManager entMan, int seed, int half)
    {
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var (kind, shape) = entMan.System<WGDenHomeSystem>().ShapeOf(seed);
        var map = entMan.System<PlanetSystem>().SpawnPlanet(Planet, runMapInit: false);
        var ground = new Entity<BiomeComponent, MapGridComponent>(map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
        biomes.SetSeed(map, ground.Comp1, seed);
        maps.SetPaused(map, true);
        maps.InitializeMap(map, unpause: false);
        yield return map;

        foreach (var made in Lay(entMan, ground, kind, shape, seed, half, 0, keepCore: false))
        {
            yield return made;
        }

        Dress(entMan, map);
        yield return map;
        var random = new Random(seed);
        foreach (var one in Start)
        {
            if (random.NextSingle() < one.Chance)
                entMan.SpawnAttachedTo(one.Ids[random.Next(one.Ids.Count)], new EntityCoordinates(map, one.At));
            yield return map;
        }
    }

    /// <summary>Takes away all the land around the core and what is on it, and lays new land there.</summary>
    public override IEnumerable<EntityUid> Renew(IEntityManager entMan, EntityUid map, int seed, int half, int number, string note)
    {
        var protos = IoCManager.Resolve<IPrototypeManager>();
        var homes = entMan.System<WGDenHomeSystem>();
        var biomes = entMan.System<BiomeSystem>();
        var (kind, shape) = (protos.Index(WGDenHomeSystem.HomeKind), homes.Shape(WGDenHome.Read(note)?.Shape, seed));
        var ground = new Entity<BiomeComponent, MapGridComponent>(map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
        foreach (var made in Clear(entMan, ground, half))
        {
            yield return made;
        }

        biomes.WgForgetGround((map, ground.Comp1));
        biomes.SetSeed(map, ground.Comp1, Numbered(seed, number));
        foreach (var made in Lay(entMan, ground, kind, shape, seed, half, number, keepCore: true))
        {
            yield return made;
        }
    }

    /// <summary>The number the land comes from, so that every reset gives another.</summary>
    private static int Numbered(int seed, int number) => unchecked(seed + number * 7919);

    private bool InCore(float x, float y) => x >= -Core && y >= -Core && x < Core && y < Core;

    /// <summary>Whoever sleeps outside of the core is laid at its edge. Everything else there goes.</summary>
    private IEnumerable<EntityUid> Clear(IEntityManager entMan, Entity<BiomeComponent, MapGridComponent> ground, int half)
    {
        var transform = entMan.System<SharedTransformSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var decals = entMan.System<DecalSystem>();
        var roofs = entMan.System<SharedRoofSystem>();
        var turf = entMan.System<TurfSystem>();
        var map = ground.Owner;
        foreach (var person in entMan.System<WGShardSystem>().PeopleIn(map))
        {
            // What they lie in may go, but they don't.
            var at = transform.GetWorldPosition(person);
            if (!InCore(at.X, at.Y))
                transform.SetCoordinates(person, Edge(at));
        }

        yield return map;
        var things = new List<EntityUid>();
        var children = entMan.GetComponent<TransformComponent>(map).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var at = entMan.GetComponent<TransformComponent>(child).LocalPosition;
            if (!InCore(at.X, at.Y))
                things.Add(child);
        }

        foreach (var thing in things)
        {
            if (!entMan.Deleted(thing))
                entMan.DeleteEntity(thing);
            yield return map;
        }

        var edge = (half + ChunkSize - 1) / ChunkSize * ChunkSize;
        var hasRoofs = entMan.TryGetComponent(map, out RoofComponent? roof);
        var tiles = new List<(Vector2i, Tile)>();
        for (var y = -edge; y < edge; y++)
        {
            tiles.Clear();
            for (var x = -edge; x < edge; x++)
            {
                if (InCore(x, y))
                    continue;

                tiles.Add((new Vector2i(x, y), Tile.Empty));
                if (hasRoofs)
                    roofs.SetRoof((map, ground.Comp2, roof), new Vector2i(x, y), false);
            }

            foreach (var (index, decal) in decals.GetDecalsIntersecting(map, new Box2(-edge, y, edge, y + 1)))
            {
                if (!InCore(decal.Coordinates.X, decal.Coordinates.Y))
                    decals.RemoveDecal(map, index);
            }

            maps.SetTiles(ground, ground.Comp2, tiles);
            yield return map;
        }

        // The nearest free place inside of the core, along its edge or further in.
        EntityCoordinates Edge(Vector2 from)
        {
            var near = new Vector2i((int) Math.Clamp(MathF.Floor(from.X), -Core, Core - 1), (int) Math.Clamp(MathF.Floor(from.Y), -Core, Core - 1));
            var free = near;
            for (var steps = 0; steps < Core * 2; steps++)
            {
                var found = false;
                for (var x = -steps; x <= steps && !found; x++)
                for (var y = -steps; y <= steps && !found; y++)
                {
                    var tile = near + new Vector2i(x, y);
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != steps || !InCore(tile.X, tile.Y) || turf.IsTileBlocked(map, tile, CollisionGroup.MobMask))
                        continue;

                    (free, found) = (tile, true);
                }

                if (found)
                    break;
            }

            return new EntityCoordinates(map, free + new Vector2(0.5f, 0.5f));
        }
    }

    /// <summary>Lays land of a shape and lets the planet grow on it.</summary>
    /// <param name="keepCore">Whether the core is there already and stays as it is.</param>
    private IEnumerable<EntityUid> Lay(IEntityManager entMan, Entity<BiomeComponent, MapGridComponent> ground, WGShardKindPrototype kind, WGLandShapePrototype shape,
        int seed, int half, int number, bool keepCore)
    {
        // Off from the start. A ghost that looks on would have the planet grow where nothing is laid yet, and in the core.
        var biomes = entMan.System<BiomeSystem>();
        biomes.SetEnabled((ground, ground.Comp1), false);
        var outside = IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<WGDenOutsidePrototype>().First(one => one.Outside == shape.Outside);

        // The arches come to stand where the same numbers put them, and all of them can be reached.
        var gates = kind.Gates is { } layout
            ? WGGatePlanner.Places(seed, number, layout.Count + (layout.Marked != null ? 1 : 0)).ConvertAll(spot => spot.Tile(half))
            : new List<Vector2i>();
        var planning = Task.Run(() => WGLandPlanner.Plan(shape.Land, shape.Outside == WGLandOutside.Water, Numbered(seed, number), half, Core, gates));
        while (!planning.IsCompleted)
        {
            yield return ground;
        }

        var random = new Random(Numbered(seed, number));
        var things = new List<(EntProtoId Id, Vector2i Tile)>();
        foreach (var made in LayGround(entMan, ground, planning.GetAwaiter().GetResult(), outside, random, things, keepCore))
        {
            yield return made;
        }

        var edge = (half + ChunkSize - 1) / ChunkSize * ChunkSize;
        for (var x = -edge; x < edge; x += ChunkSize)
        for (var y = -edge; y < edge; y += ChunkSize)
        {
            biomes.WgLoadChunk(ground, new Vector2i(x, y), hold: false);
            yield return ground;
        }

        biomes.WgForgetLaid((ground, ground.Comp1));
        foreach (var (id, tile) in things)
        {
            entMan.SpawnAttachedTo(id, new EntityCoordinates(ground, tile + new Vector2(0.5f, 0.5f)));
            yield return ground;
        }
    }
    public override void Dress(IEntityManager entMan, EntityUid map)
    {
        entMan.System<WGTerrainAtmosphereSystem>().AddTo(map, surface: true);
        entMan.System<WGPlanetWeatherSystem>().LightNights(map);
    }

    /// <summary>Lays what isn't land, the ways over gaps and the core, and keeps the planet from growing on them.</summary>
    private IEnumerable<EntityUid> LayGround(IEntityManager entMan, Entity<BiomeComponent, MapGridComponent> ground, WGLandPlan plan,
        WGDenOutsidePrototype outside, Random random, List<(EntProtoId, Vector2i)> things, bool keepCore)
    {
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var defs = IoCManager.Resolve<ITileDefinitionManager>();
        var tiles = new List<(Vector2i, Tile)>();
        var kept = new List<Vector2i>();
        for (var y = -plan.Half; y < plan.Half; y++)
        {
            tiles.Clear();
            kept.Clear();
            for (var x = -plan.Half; x < plan.Half; x++)
            {
                var at = new Vector2i(x, y);
                switch (plan[x, y])
                {
                    case WGLandTile.Outside:
                        if (outside.Things.Count > 0 && random.NextSingle() < outside.Density)
                            things.Add((outside.Things[random.Next(outside.Things.Count)], at));
                        tiles.Add((at, outside.Tile is { } around ? Lay(around) : Natural(at)));
                        break;
                    case WGLandTile.Pass:
                        tiles.Add((at, Lay(Pass)));
                        break;
                    case WGLandTile.Core when keepCore:
                        kept.Add(at);
                        break;
                    case WGLandTile.Core:
                        tiles.Add((at, Natural(at)));
                        break;
                }
            }

            maps.SetTiles(ground, ground.Comp2, tiles);
            biomes.WgPinTiles((ground, ground.Comp1), tiles.ConvertAll(tile => tile.Item1).Concat(kept).ToList());
            yield return ground;
        }

        Tile Lay(ProtoId<ContentTileDefinition> id)
        {
            var def = (ContentTileDefinition) defs[id.Id];
            return new Tile(def.TileId, variant: (byte) random.Next(def.Variants));
        }

        Tile Natural(Vector2i at) => biomes.TryGetBiomeTile(ground, ground.Comp2, at, out var natural) ? natural.Value : Lay(Pass);
    }
}
