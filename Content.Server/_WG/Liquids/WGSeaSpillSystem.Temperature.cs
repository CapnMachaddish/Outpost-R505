using Content.Server._WG.Planets;
using Content.Server.Parallax;
using Content.Shared._WG.Liquids;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

/// <summary>
/// Where open water's temperature comes from: a world's sea or lakes follow its seasonal air unless the surface recipe
/// fixes the sea, the sea cools with depth to its deep temperature, and floodwater is the sea it came from.
/// </summary>
public sealed partial class WGSeaSpillSystem
{
    [Dependency] private WGPlanetClimateSystem _climate = default!;
    [Dependency] private BiomeSystem _biome = default!;

    /// <summary>Surface water on a map in kelvin: the recipe's sea, else the world's seasonal air, else 25 C.</summary>
    public float SurfaceWater(EntityUid? map)
    {
        if (map is not { } uid)
            return WGWaterTemperature.Default;
        if (TryComp<WGOceanLayerComponent>(uid, out var ocean) && ocean.SeaTemperature is { } fixedSea)
            return fixedSea;
        return _climate.GetSeasonalTemperature(uid) is { } air ? WGWaterTemperature.FromAir(air) : WGWaterTemperature.Default;
    }

    /// <summary>Sea water on a map at a depth in metres, in kelvin. A map without a sea keeps its surface water all the way down.</summary>
    public float SeaWater(EntityUid? map, float depth)
    {
        var surface = SurfaceWater(map);
        return map is { } uid && TryComp<WGOceanLayerComponent>(uid, out var ocean)
            ? WGWaterTemperature.AtDepth(surface, ocean.DeepTemperature, depth)
            : surface;
    }

    /// <summary>Floodwater in a hull or compartment, in kelvin: the sea at its depth on the seabed, else the surface water.</summary>
    public float FloodWater(EntityUid uid, Vector2i cell)
    {
        var map = Transform(uid).MapUid;
        return CompOrNull<WGOceanLayerComponent>(map)?.Submerged == true && TryComp<MapGridComponent>(uid, out var grid)
            ? SeaWater(map, SeaDepth((uid, grid), map!.Value, cell))
            : SurfaceWater(map);
    }

    /// <summary>Metres of sea over a submerged cell: its bed tile, or for a hull or built floor the natural bed at that spot.</summary>
    private float SeaDepth(Entity<MapGridComponent> grid, EntityUid map, Vector2i cell)
    {
        if (_map.TryGetTile(grid.Comp, cell, out var tile) && BedDepth(tile) is > 0f and var depth)
            return depth;
        if (!TryComp<MapGridComponent>(map, out var bed))
            return WGWaterTemperature.DeepDepth;
        var at = _map.WorldToTile(map, bed, _map.GridTileToWorldPos(grid, grid.Comp, cell));
        if (_map.TryGetTile(bed, at, out tile) && BedDepth(tile) is > 0f and var under)
            return under;
        return TryComp<BiomeComponent>(map, out var biome) &&
            _biome.TryGetBiomeTile(at, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var natural)
            ? BedDepth(natural.Value)
            : WGWaterTemperature.DeepDepth;
    }

    private float BedDepth(Tile tile) => _turf.GetContentTileDefinition(tile).WGBedDepth;

    /// <summary>Natural open water on a surface tile in kelvin: the sea on an ocean world, else a lake that follows the season.</summary>
    private float OpenWater(EntityUid? map, ContentTileDefinition def)
    {
        var water = SurfaceWater(map);
        return def.ID == "WGPolarLake" ? MathF.Min(water, 275.15f) : water;
    }
}
