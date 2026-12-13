using System.Numerics;
using Content.Server._WG.Caverns;
using Content.Server.Parallax;
using Content.Shared._WG.Caverns;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Vehicles.Falling;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Server._WG.Vehicles.Falling;

/// <summary>The server's part of vehicle falling: it can tell planet ground nobody has loaded from a hole.</summary>
public sealed partial class VehicleFallSystem : SharedVehicleFallSystem
{
    [Dependency] private BiomeSystem _biome = default!;

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGCavernMouthSystem _mouths = default!;

    /// <inheritdoc/>
    protected override bool FindStairs(EntityUid map, Vector2 position, out EntityUid destination,
        out Vector2 centre, out Vector2 direction)
    {
        destination = default;
        centre = direction = default;
        var ascending = TryComp<WGCavernLayerComponent>(map, out var layer);
        var surface = layer?.Ground ?? map;
        if (!TryComp<WGCavernGroundComponent>(surface, out var ground) ||
            !TryComp<MapGridComponent>(ground.Cavern, out var lower))
            return false;

        // Only a straight approach from the foot or the lip counts. Built stairs aren't in Stairways.
        var origin = position.Floored();
        var nearest = 3.5f;
        for (var x = -4; x <= 4; x++)
        for (var y = -4; y <= 4; y++)
        {
            var tile = origin + new Vector2i(x, y);
            if (!ground.Shades.ContainsKey(tile))
                continue;

            foreach (var uid in _maps.GetAnchoredEntities(ground.Cavern, lower, tile))
            {
                if (!TryComp<WGCavernStairsComponent>(uid, out var stairs) || !stairs.Open)
                    continue;

                var travel = Transform(uid).LocalRotation.GetCardinalDir().ToIntVec() * (ascending ? -1 : 1);
                var middle = (Vector2) tile + new Vector2(0.5f);
                var delta = middle - position;
                var forward = Vector2.Dot(delta, travel);
                if (forward <= 0f || forward >= nearest || (delta - forward * (Vector2) travel).LengthSquared() > 0.75f * 0.75f ||
                    !_mouths.IsOpenAbove((surface, ground), tile))
                    continue;

                nearest = forward;
                centre = middle;
                direction = travel;
            }
        }

        destination = ascending ? surface : ground.Cavern;
        if (direction == Vector2.Zero || !TryComp<MapGridComponent>(destination, out var grid))
            return false;

        if (TryComp<BiomeComponent>(destination, out var biome))
            _biome.WgLoadStairsLanding((destination, biome, grid), centre.Floored());

        return true;
    }

    /// <inheritdoc/>
    // The same reading as CE's own fall: an empty tile of a planet layer that is neither pinned nor in a loaded chunk is
    // ground whose chunk is not loaded, and a body over it stands.
    protected override bool IsUnloadedGround(EntityUid grid, Vector2i tile)
    {
        if (!HasComp<WGPlanetLayerComponent>(grid) || !TryComp<BiomeComponent>(grid, out var biome))
            return false;

        Entity<BiomeComponent> ground = (grid, biome);
        return !_biome.WgIsPinned(ground, tile) && !_biome.WgIsChunkLoaded(ground, tile);
    }
}
