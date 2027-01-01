using System.Linq;
using Content.Server._WG.Wolfmed.Gore;
using Content.Server.Chemistry.TileReactions;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

public sealed partial class WGSplashSystem
{
    /// <summary>
    /// Washes the tile of a wall, window or door that stopped the liquid, as the floor in front of it is washed: blood on
    /// a wall lies on the wall's own tile. Only the cleaning runs there, so nothing spills or burns inside the wall.
    /// </summary>
    private void WashWall(Entity<MapGridComponent> grid, Vector2i cell, ReagentQuantity[] dose)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, cell, out var tile) || tile.Tile.IsEmpty)
            return;

        foreach (var (reagent, quantity) in dose)
        {
            if (!_proto.TryIndex<ReagentPrototype>(reagent.Prototype, out var proto))
                continue;

            var left = quantity;
            foreach (var reaction in proto.TileReactions.Where(r => r is CleanDecalsReaction or WolfmedCleanSplats))
            {
                left -= reaction.TileReact(tile, proto, left, EntityManager, reagent.Data);
            }
        }
    }
}
