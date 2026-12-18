using Content.Server.Construction;
using Content.Shared._WG.Lathe;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.Lathe;

/// <summary>
/// Sizes a silo by its matter bins.
/// </summary>
public sealed partial class FabricationSiloSystem
{
    private void InitializeUpgrades()
    {
        SubscribeLocalEvent<FabricationSiloComponent, RefreshPartsEvent>(OnRefreshParts);
        SubscribeLocalEvent<FabricationSiloComponent, UpgradeExamineEvent>(OnUpgradeExamine);
    }

    private void OnRefreshParts(Entity<FabricationSiloComponent> ent, ref RefreshPartsEvent args)
    {
        var rating = args.PartRatings.GetValueOrDefault(ent.Comp.CapacityPart.Id, 1f);
        ent.Comp.CapacityScalar = 1f + ent.Comp.CapacityPerRating * Math.Max(rating - 1f, 0f);
        Dirty(ent);

        // Stock over a smaller tank's size stays until it is used.
        if (TryGetSolution(ent, out var soln, out var solution))
        {
            var capacity = FixedPoint2.New(ent.Comp.MaxReagents * ent.Comp.CapacityScalar);
            _solutions.SetCapacity(soln.Value, FixedPoint2.Max(capacity, solution.Volume));
        }
    }

    private void OnUpgradeExamine(Entity<FabricationSiloComponent> ent, ref UpgradeExamineEvent args)
    {
        args.AddPercentageUpgrade("fabrication-silo-upgrade-capacity", ent.Comp.CapacityScalar);
    }
}
