using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.Caverns;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Parallax;
using Content.Shared._WG.Planets;
using Content.Shared._WG.TrenchWar;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.TrenchWar;

/// <summary>
/// Lays a trench world's tiles before its ground forms; the biome grows the banks, sandbags and wire on them.
/// </summary>
public sealed partial class WGTrenchWorldSystem : EntitySystem
{
    public const string MudTile = "WGFloorVallumMud";
    public const string FloorTile = "WGFloorTrenchDuckboard";
    public const string DugoutTile = "WGFloorTrenchDugout";
    public const string BankTile = "WGFloorTrenchBank";
    public const string BagsTile = "WGFloorTrenchBags";
    public const string WireTile = "WGFloorVallumWireMud";

    /// <summary>Tiles laid in one call; the wait between calls keeps a tick inside the generation budget.</summary>
    private const int Batch = 768;

    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TileSystem _tile = default!;
    [Dependency] private WGPlanetPreloadSystem _preload = default!;

    public override void Initialize()
    {
        base.Initialize();
        // Before the cavern mouths and the sites, which then keep off the tiles laid here.
        SubscribeLocalEvent<WGPlanetPreloadStartingEvent>(OnPreloadStarting,
            before: new[] { typeof(WGCavernMouthSystem), typeof(WGPlanetPoiSystem) });
        SubscribeLocalEvent<WGTerrainOpenTilesEvent>(OnTerrainOpenTiles);
    }

    /// <summary>The works are open ground like the mud round them: a trench holds no air of its own.</summary>
    private void OnTerrainOpenTiles(ref WGTerrainOpenTilesEvent args)
    {
        if (!args.Tiles.Contains(MudTile))
            return;

        foreach (var id in new[] { FloorTile, DugoutTile, BankTile, BagsTile, WireTile })
        {
            args.Tiles.Add(id);
        }
    }

    private void OnPreloadStarting(ref WGPlanetPreloadStartingEvent args)
    {
        if (!TryComp<WGTrenchWorldComponent>(args.Ground, out var world) || HasComp<WGTrenchFrontComponent>(args.Ground))
            return;

        var radius = (int) args.Radius;
        var front = AddComp<WGTrenchFrontComponent>(args.Ground);
        front.Seed = world.Seed ?? _random.Next();
        front.Origin = new Vector2i((int) MathF.Floor(args.Centre.X), (int) MathF.Floor(args.Centre.Y));
        front.Plan = WGTrenchPlanner.Plan(front.Seed, radius);

        var laying = LayAsync(args.Ground, front);
        args.Holds.Add(laying);
        args.Claims.Add(laying);
    }

    /// <summary>Lays the plan's tiles, a batch at a time within the generation budget.</summary>
    private async Task LayAsync(EntityUid ground, WGTrenchFrontComponent front)
    {
        if (!TryComp<MapGridComponent>(ground, out var grid) || !TryComp<BiomeComponent>(ground, out var biome))
            return;

        var defs = new Dictionary<WGTrenchCell, ContentTileDefinition>
        {
            [WGTrenchCell.Floor] = (ContentTileDefinition) _tiles[FloorTile],
            [WGTrenchCell.Dugout] = (ContentTileDefinition) _tiles[DugoutTile],
            [WGTrenchCell.Bank] = (ContentTileDefinition) _tiles[BankTile],
            [WGTrenchCell.Bags] = (ContentTileDefinition) _tiles[BagsTile],
            [WGTrenchCell.Wire] = (ContentTileDefinition) _tiles[WireTile],
            [WGTrenchCell.Gap] = (ContentTileDefinition) _tiles[MudTile],
        };

        var total = front.Plan.Cells.Count;
        var done = 0;
        var batch = new List<(Vector2i, Tile)>(Batch);
        _preload.ReportProgress(ground, "trenches", WGWorldFormingStage.Sites, 0f);
        foreach (var (cell, kind) in front.Plan.Cells)
        {
            var at = front.Origin + cell;
            done++;
            // Whatever claimed a tile first, such as a cavern mouth, keeps it.
            if (_biome.WgIsPinned((ground, biome), at))
                continue;

            var def = defs[kind];
            batch.Add((at, new Tile(def.TileId, variant: _tile.PickVariant(def, front.Seed + at.X * 73856093 + at.Y * 19349663))));
            if (batch.Count < Batch)
                continue;

            _maps.SetTiles(ground, grid, batch);
            batch.Clear();
            _preload.ReportProgress(ground, "trenches", WGWorldFormingStage.Sites, (float) done / Math.Max(1, total));
            await _preload.Breathe();
            if (TerminatingOrDeleted(ground))
                return;
        }

        if (batch.Count > 0)
            _maps.SetTiles(ground, grid, batch);

        front.Laid = true;
        _preload.ReportProgress(ground, "trenches", WGWorldFormingStage.Sites, 1f);
        Log.Info($"Laid {total} trench tiles on {ToPrettyString(ground)} (seed {front.Seed}).");
    }

    /// <summary>A plan tile's place on the ground.</summary>
    public EntityCoordinates Coordinates(EntityUid ground, WGTrenchFrontComponent front, Vector2i cell)
    {
        return new EntityCoordinates(ground, new Vector2(front.Origin.X + cell.X + 0.5f, front.Origin.Y + cell.Y + 0.5f));
    }

    /// <summary>The plan tile a point on the ground lies in.</summary>
    public Vector2i CellOf(WGTrenchFrontComponent front, Vector2 local)
    {
        return new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y)) - front.Origin;
    }
}
