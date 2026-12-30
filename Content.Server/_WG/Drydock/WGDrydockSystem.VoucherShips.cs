using Content.Server._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Ships bought with a voucher. The voucher costs far less to print than its ship lists for, so a chop shop pays by the
/// voucher, whoever breaks the ship.
/// </summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>The least any printed voucher costs in materials for one of each ship, worked out on first use.</summary>
    private Dictionary<ProtoId<VesselPrototype>, double>? _voucherCosts;

    /// <summary>
    /// What a ship's cheapest voucher costs to print, at the appraised value of its materials and parts, for each ship it can
    /// buy. Zero for a ship no lathe prints a voucher for.
    /// </summary>
    public double VoucherCost(ProtoId<VesselPrototype> design)
    {
        if (_voucherCosts != null)
            return _voucherCosts.GetValueOrDefault(design);

        _voucherCosts = new Dictionary<ProtoId<VesselPrototype>, double>();
        foreach (var recipe in _prototype.EnumeratePrototypes<LatheRecipePrototype>())
        {
            if (recipe.Result is not { } result
                || !_prototype.TryIndex(result, out var product)
                || !product.TryComp<ShipyardVoucherComponent>(out var voucher, Factory))
                continue;

            var cost = 0.0;
            foreach (var (material, amount) in recipe.Materials)
            {
                cost += _prototype.Index(material).Price * amount;
            }

            foreach (var (part, count) in recipe.Entities)
            {
                cost += _pricing.GetEstimatedPrice(_prototype.Index<EntityPrototype>(part)) * count;
            }

            cost /= Math.Max(voucher.RedemptionsLeft, 1u);
            foreach (var ship in voucher.Vessels)
            {
                if (!_voucherCosts.TryGetValue(ship, out var least) || cost < least)
                    _voucherCosts[ship] = cost;
            }
        }

        return _voucherCosts.GetValueOrDefault(design);
    }
}
