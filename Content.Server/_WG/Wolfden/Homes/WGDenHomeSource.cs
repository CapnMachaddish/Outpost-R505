using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._DV.Planet;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server._WG.Shapes;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server.Parallax;
using Content.Shared._DV.Planet;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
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
        var protos = IoCManager.Resolve<IPrototypeManager>();
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var (kind, shape) = entMan.System<WGDenHomeSystem>().ShapeOf(seed);
        var outside = protos.EnumeratePrototypes<WGDenOutsidePrototype>().First(one => one.Outside == shape.Outside);

        var map = entMan.System<PlanetSystem>().SpawnPlanet(Planet, runMapInit: false);
        var ground = new Entity<BiomeComponent, MapGridComponent>(map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
        biomes.SetSeed(map, ground.Comp1, seed);
        maps.SetPaused(map, true);
        maps.InitializeMap(map, unpause: false);
        yield return map;

        // The arches come to stand where the same numbers put them, and all of them can be reached.
        var gates = kind.Gates is { } layout
            ? WGGatePlanner.Places(seed, 0, layout.Count + (layout.Marked != null ? 1 : 0)).ConvertAll(spot => spot.Tile(half))
            : new List<Vector2i>();
        var planning = Task.Run(() => WGLandPlanner.Plan(shape.Land, shape.Outside == WGLandOutside.Water, seed, half, Core, gates));
        while (!planning.IsCompleted)
        {
            yield return map;
        }

        var plan = planning.GetAwaiter().GetResult();
        var random = new Random(seed);
        var things = new List<(EntProtoId Id, Vector2i Tile)>();
        foreach (var made in LayGround(entMan, ground, plan, outside, random, things))
        {
            yield return made;
        }

        var edge = (half + ChunkSize - 1) / ChunkSize * ChunkSize;
        for (var x = -edge; x < edge; x += ChunkSize)
        for (var y = -edge; y < edge; y += ChunkSize)
        {
            biomes.WgLoadChunk(ground, new Vector2i(x, y), hold: false);
            yield return map;
        }

        biomes.SetEnabled((map, ground.Comp1), false);
        biomes.WgForgetLaid((map, ground.Comp1));
        Dress(entMan, map);
        yield return map;

        foreach (var (id, tile) in things)
        {
            entMan.SpawnAttachedTo(id, new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f)));
            yield return map;
        }

        foreach (var one in Start)
        {
            if (random.NextSingle() < one.Chance)
                entMan.SpawnAttachedTo(one.Ids[random.Next(one.Ids.Count)], new EntityCoordinates(map, one.At));
            yield return map;
        }
    }

    public override void Dress(IEntityManager entMan, EntityUid map)
    {
        entMan.System<WGTerrainAtmosphereSystem>().AddTo(map, surface: true);
        entMan.System<WGPlanetWeatherSystem>().LightNights(map);
    }

    /// <summary>Lays what isn't land, the ways over gaps and the core, and keeps the planet from growing on them.</summary>
    private IEnumerable<EntityUid> LayGround(IEntityManager entMan, Entity<BiomeComponent, MapGridComponent> ground, WGLandPlan plan,
        WGDenOutsidePrototype outside, Random random, List<(EntProtoId, Vector2i)> things)
    {
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var defs = IoCManager.Resolve<ITileDefinitionManager>();
        var tiles = new List<(Vector2i, Tile)>();
        for (var y = -plan.Half; y < plan.Half; y++)
        {
            tiles.Clear();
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
                    case WGLandTile.Core:
                        tiles.Add((at, Natural(at)));
                        break;
                }
            }

            maps.SetTiles(ground, ground.Comp2, tiles);
            biomes.WgPinTiles((ground, ground.Comp1), tiles.ConvertAll(tile => tile.Item1));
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
