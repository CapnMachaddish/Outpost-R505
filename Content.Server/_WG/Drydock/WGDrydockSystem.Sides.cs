using System.Linq;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Drydock;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Drydock;

/// <summary>Hull plating bought for one side of a ship, priced by the walls on that side.</summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>Lists the work to plate one side of a ship up to a tier (the line's next at 0), or the reason it can't be sold.</summary>
    private string? BuildSideWork(EntityUid ship, WGDrydockConsoleComponent comp, string refitId, WGRefitSide side, int tier,
        out List<WGDrydockWorkItem> items)
    {
        if (BuildRefitWork(ship, comp, refitId, tier, out items) is { } denial)
            return denial;

        // Only plating is sold by the side.
        if (!_prototype.TryIndex<WGShipRefitPrototype>(refitId, out var refit) || refit.Effect is not WGHullPlatingRefit
            || !TryComp<MapGridComponent>(ship, out var grid))
            return Loc.GetString("drydock-console-unknown-refit");

        var front = HelmTurn(ship);
        items.RemoveAll(item => WGRefitSideOrder.SideOf(item.LocalPos, grid.LocalAABB, front) != side);
        return items.Count == 0 ? Loc.GetString("wg-drydock-side-done") : null;
    }

    /// <summary>Prices each side of the ship from the whole line's work for a tier.</summary>
    private void AddSides(WGDrydockRefitStep step, string refitId, EntityUid console, EntityUid ship, WGDrydockConsoleComponent comp,
        List<WGDrydockWorkItem> items)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return;

        var front = HelmTurn(ship);
        var bySide = items.ToLookup(item => WGRefitSideOrder.SideOf(item.LocalPos, grid.LocalAABB, front));
        foreach (var side in Enum.GetValues<WGRefitSide>())
        {
            var walls = bySide[side].ToList();
            step.Sides.Add(new WGDrydockSideEntry
            {
                Side = side,
                Walls = walls.Count,
                Price = walls.Count == 0 ? 0 : WorkPrice(console, ship, comp, refitId, walls),
                Materials = SumBills(walls),
            });
        }
    }

    /// <summary>How far the ship's helm is turned from its north, so its front is the pilot's; zero without a helm.</summary>
    private Angle HelmTurn(EntityUid ship)
    {
        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == ship && xform.ParentUid == ship)
                return xform.LocalRotation;
        }

        return Angle.Zero;
    }
}
