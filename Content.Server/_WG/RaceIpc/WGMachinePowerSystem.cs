using Content.Server._WG.Synthetics;
using Content.Server.Power.EntitySystems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// Pays for what a machine person does: from the cell of a chassis, wherever that sits, or out of the stomach of a body of
/// flesh with instruments in it.
/// </summary>
public sealed partial class WGMachinePowerSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;

    /// <summary>Food for a unit of charge, so that a share of a full stomach (150) is the same share of a medium cell (720).</summary>
    private const float FoodPerCharge = 0.2f;

    /// <summary>Whether this body has no chassis, and pays in food.</summary>
    public bool RunsOnFood(EntityUid uid)
    {
        return !_panel.IsSynthetic(uid);
    }

    public bool Has(EntityUid uid, float charge)
    {
        if (!RunsOnFood(uid))
            return _panel.TryGetCell(uid, out var cell) && cell.Value.Comp.CurrentCharge >= charge;

        // Never the last of it: nobody starves for a radio line.
        return TryComp<HungerComponent>(uid, out var hunger)
               && !_hunger.IsHungerBelowState(uid, HungerThreshold.Peckish, _hunger.GetHunger(hunger) - charge * FoodPerCharge, hunger);
    }

    /// <summary>Takes the charge, or takes nothing and gives false.</summary>
    public bool TryUse(EntityUid uid, float charge)
    {
        if (!Has(uid, charge))
            return false;

        if (!RunsOnFood(uid))
            return _panel.TryGetCell(uid, out var cell) && _battery.TryUseCharge(cell.Value.Owner, charge, cell.Value.Comp);

        _hunger.ModifyHunger(uid, -charge * FoodPerCharge);
        return true;
    }
}
