using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._DV.Planet;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.PlanetCities.Plots;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server._WG.Shards;
using Content.Server.Decals;
using Content.Server.Parallax;
using Content.Shared._DV.Planet;
using Content.Shared.EntityTable;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden;

/// <summary>
/// The hub: a piece of a planet with what <see cref="WGHubPlanner"/> made of two numbers. The season's gives the middle,
/// the zone's own everything beyond.
/// </summary>
public sealed partial class WGDenHubSource : WGShardSource
{
    private const int ChunkSize = 8;

    [DataField(required: true)]
    public ProtoId<PlanetPrototype> Planet;

    [DataField(required: true)]
    public ProtoId<WGDenAnchorPrototype> Anchor;

    /// <summary>Who keeps the shops, where there are people. Each comes before any comes a second time.</summary>
    [DataField]
    public List<EntProtoId> Keepers = new();

    /// <summary>What the map itself gets, such as rules for its floor.</summary>
    [DataField]
    public ComponentRegistry Components = new();

    /// <summary>What ways and the road around the clearing are made of.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Path = "FloorDirt";

    /// <summary>How much of the open ground is left to the planet to grow on.</summary>
    [DataField]
    public float Growth = 0.12f;

    public override IEnumerable<EntityUid> Make(IEntityManager entMan, int seed, int half)
    {
        var protos = IoCManager.Resolve<IPrototypeManager>();
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var anchor = protos.Index(Anchor);
        var hub = entMan.System<WGDenSystem>().Describe(seed);
        var form = protos.Index(hub.Form);

        var map = entMan.System<PlanetSystem>().SpawnPlanet(Planet, runMapInit: false);
        var ground = new Entity<BiomeComponent, MapGridComponent>(map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
        entMan.AddComponents(map, Components);
        biomes.SetSeed(map, ground.Comp1, hub.Season);
        maps.SetPaused(map, true);
        maps.InitializeMap(map, unpause: false);
        yield return map;

        var look = protos.EnumeratePrototypes<WGDenLookPrototype>().FirstOrDefault(one => one.Form == hub.Form);
        var plots = look == null ? null : entMan.System<WGCityPlotSystem>().Ground();
        var planning = Task.Run(async () =>
        {
            var centre = WGHubPlanner.PlanCentre(hub.Season, half, new WGHubCentreSettings { Respect = anchor.Respect });
            var whole = WGHubPlanner.Plan(centre, form, hub.Folk, seed);
            var made = plots == null ? new List<WGHubBuilding>() : WGHubBuilder.Build(whole, await plots, seed);
            return (whole, made, WGHubBuilder.Paths(whole, made), look?.Lamp == null ? new List<Vector2i>() : WGHubBuilder.Lamps(whole, made, look.LampsApart));
        });
        while (!planning.IsCompleted)
        {
            yield return map;
        }

        var (plan, buildings, paths, lamps) = planning.GetAwaiter().GetResult();

        // Trodden ground for the counter of each shop in the open and for who stands before it, so that nothing grows there.
        foreach (var thing in plan.Things.Where(thing => thing.Shop && hub.Folk != WGHubFolk.PlayersOnly))
        {
            var front = Keeper(thing);
            for (var step = 0; step < 2; step++)
            {
                front -= new Vector2i(0, 1);
                if (plan.Contains(front.X, front.Y) && plan[front.X, front.Y] is (WGHubTile.Open or WGHubTile.Rim))
                    paths.Add(front);
            }
        }

        var comp = entMan.EnsureComponent<WGDenHubComponent>(map);
        comp.Hub = hub;
        comp.Arrivals = Arrivals(plan, anchor.Respect);
        var random = new Random(seed);
        foreach (var made in LayGround(entMan, ground, plan, paths, anchor.Respect, look, random))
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

        PlaceAnchor(entMan, map, anchor, hub.Season);
        yield return map;

        var sites = protos.EnumeratePrototypes<WGDenSitePrototype>().OrderBy(site => site.ID, StringComparer.Ordinal).ToList();
        var keepers = new Queue<EntProtoId>(Keepers.OrderBy(_ => random.Next()));
        foreach (var thing in plan.Things)
        {
            Furnish(entMan, map, thing, sites, hub.Folk, random);
            yield return map;
            if (!thing.Shop || hub.Folk == WGHubFolk.PlayersOnly)
                continue;

            OpenShop(entMan, map, Keeper(thing), keepers);
            yield return map;
        }

        if (look == null)
            yield break;

        foreach (var made in BuildCity(entMan, (map, ground.Comp2), buildings, lamps, look, hub, keepers, random))
        {
            yield return made;
        }

        foreach (var lot in plan.Lots.Where(lot => !WGHubBuilder.HasBuilding(lot.Use)))
        {
            Furnish(entMan, map, new WGHubPlacedThing(lot.Area, $"{lot.Use}", lot.Area.Height > lot.Area.Width, false), sites, hub.Folk, random);
            yield return map;
        }
    }

    public override void Dress(IEntityManager entMan, EntityUid map)
    {
        entMan.System<WGTerrainAtmosphereSystem>().AddTo(map, surface: true);
        entMan.System<WGPlanetWeatherSystem>().LightNights(map);
    }

    /// <summary>
    /// Lays what is planned before the planet grows, and keeps the planet off it: a tile that is pinned gets neither its
    /// floor nor its plants.
    /// </summary>
    private IEnumerable<EntityUid> LayGround(IEntityManager entMan, Entity<BiomeComponent, MapGridComponent> ground, WGHubPlan plan, HashSet<Vector2i> paths, int respect,
        WGDenLookPrototype? look, Random random)
    {
        var biomes = entMan.System<BiomeSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var defs = IoCManager.Resolve<ITileDefinitionManager>();
        var path = (ContentTileDefinition) defs[(look?.Road ?? Path).Id];
        var pavement = (ContentTileDefinition) defs[(look?.Pavement ?? Path).Id];
        var growth = look?.Growth ?? Growth;
        var tiles = new List<(Vector2i, Tile)>();
        for (var y = -plan.Half; y < plan.Half; y++)
        {
            tiles.Clear();
            for (var x = -plan.Half; x < plan.Half; x++)
            {
                var at = new Vector2i(x, y);
                if (paths.Contains(at))
                {
                    tiles.Add((at, new Tile(pavement.TileId, variant: (byte) random.Next(pavement.Variants))));
                    continue;
                }

                switch (plan[x, y])
                {
                    case WGHubTile.Street:
                        tiles.Add((at, new Tile(path.TileId, variant: (byte) random.Next(path.Variants))));
                        continue;
                    case WGHubTile.Wild when new Vector2(x, y).Length() > respect + 1:
                    case WGHubTile.Open when random.NextSingle() < growth:
                    case WGHubTile.Rim:
                        continue;
                }

                if (biomes.TryGetBiomeTile(ground, ground.Comp2, at, out var natural))
                    tiles.Add((at, natural.Value));
            }

            maps.SetTiles(ground, ground.Comp2, tiles);
            biomes.WgPinTiles((ground, ground.Comp1), tiles.ConvertAll(tile => tile.Item1));
            yield return ground;
        }
    }

    /// <summary>Where the keeper of a shop in the open stands: in the middle of its south side, with the counter before them.</summary>
    private static Vector2i Keeper(WGHubPlacedThing thing) => new((int) thing.Area.Center.X, thing.Area.Bottom);

    /// <summary>The road tiles nearest the clearing.</summary>
    private static List<Vector2i> Arrivals(WGHubPlan plan, int respect)
    {
        var road = new List<Vector2i>();
        var reach = respect + 12;
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        {
            if (new Vector2(x, y).Length() <= reach && plan.Contains(x, y) && plan[x, y] == WGHubTile.Street)
                road.Add(new Vector2i(x, y));
        }

        return road;
    }

    /// <summary>The middle looks the same all season, so its numbers are the season's.</summary>
    private static void PlaceAnchor(IEntityManager entMan, EntityUid map, WGDenAnchorPrototype anchor, int season)
    {
        var random = new Random(season);
        var middle = new Vector2(0.5f, 0.5f);
        entMan.SpawnAttachedTo(anchor.Entity, new EntityCoordinates(map, middle));
        foreach (var scatter in anchor.Around)
        {
            for (var i = 0; i < scatter.Count; i++)
            {
                var angle = random.NextSingle() * MathF.PI * 2;
                var reach = scatter.Reach.X + random.NextSingle() * (scatter.Reach.Y - scatter.Reach.X);
                var tile = (middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach).Floored();
                if (scatter.Things.Count > 0)
                    entMan.SpawnAttachedTo(scatter.Things[random.Next(scatter.Things.Count)], new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f)));
                if (scatter.Decals.Count > 0)
                    entMan.System<DecalSystem>().TryAddDecal(scatter.Decals[random.Next(scatter.Decals.Count)].Id, new EntityCoordinates(map, tile), out _);
            }
        }
    }

    private static void Furnish(IEntityManager entMan, EntityUid map, WGHubPlacedThing thing, List<WGDenSitePrototype> sites, WGHubFolk folk, Random random)
    {
        var size = thing.Upright ? new Vector2i(thing.Area.Height, thing.Area.Width) : thing.Area.Size;
        var fitting = sites.Where(site => site.Kind == thing.Kind && site.Room.X <= size.X && site.Room.Y <= size.Y).ToList();
        if (fitting.Count == 0)
            return;

        var left = random.NextSingle() * fitting.Sum(site => site.Weight);
        var chosen = fitting.FirstOrDefault(site => (left -= site.Weight) <= 0) ?? fitting[^1];
        foreach (var one in chosen.Things)
        {
            if (random.NextSingle() < one.Chance)
                entMan.SpawnAttachedTo(one.Ids[random.Next(one.Ids.Count)], new EntityCoordinates(map, Place(one.At)));
        }

        if (folk == WGHubFolk.PlayersOnly || chosen.Folk == null || folk == WGHubFolk.Few && random.NextSingle() < 0.7f)
            return;

        var count = random.Next(1, chosen.MostFolk + 1);
        for (var i = 0; i < count; i++)
        {
            foreach (var id in entMan.System<EntityTableSystem>().GetSpawns(chosen.Folk, random))
            {
                entMan.SpawnAttachedTo(id, new EntityCoordinates(map, Place(new Vector2(i * 1.5f - 0.5f, -1.5f))));
            }
        }

        Vector2 Place(Vector2 at) => thing.Area.Center + (thing.Upright ? new Vector2(at.Y, at.X) : at);
    }
}