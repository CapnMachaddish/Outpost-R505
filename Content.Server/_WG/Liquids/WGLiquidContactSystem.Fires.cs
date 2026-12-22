using Content.Shared._WG.Liquids;
using Content.Shared.Atmos.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

// Fires that never move, so no contact check runs for them.
public sealed partial class WGLiquidContactSystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGLiquidSystem _liquids = default!;

    private void InitializeFires()
    {
        SubscribeLocalEvent<MapGridComponent, WGColumnChangedEvent>(OnColumnChanged);
    }

    private void OnColumnChanged(Entity<MapGridComponent> grid, ref WGColumnChangedEvent args)
    {
        if (args.Column.Depth <= 0f || args.Column.Frozen)
            return;

        foreach (var anchored in _map.GetAnchoredEntities(grid.Owner, grid.Comp, args.Cell))
        {
            if (TryComp<FlammableComponent>(anchored, out var fire))
                Douse((anchored, fire));
        }
    }

    /// <summary>Whether floodwater stands on the tile, over any catwalk.</summary>
    public bool Flooded(Entity<MapGridComponent> grid, Vector2i cell) =>
        _map.TryGetTileRef(grid, grid.Comp, cell, out var tile) &&
        _liquids.At(grid, cell, tile.Tile) is { Flood: true, Frozen: false };

    /// <summary>Puts out a fire standing in clean water. A catwalk keeps it above a pool, but not above a flood.</summary>
    public void Douse(Entity<FlammableComponent> fire)
    {
        var xform = Transform(fire);
        if (!fire.Comp.OnFire || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;

        var cell = _map.TileIndicesFor(grid, map, xform.Coordinates);
        var column = Flooded((grid, map), cell) && _map.TryGetTileRef(grid, map, cell, out var tile)
            ? _liquids.At(grid, cell, tile.Tile)
            : _liquids.Contact(fire);
        if (_sea.Sample(fire, column).Clean)
            _flammable.Extinguish(fire, fire.Comp);
    }
}
