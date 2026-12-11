using Content.Server.Cargo.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.FlatpackPrices;

/// <summary>
/// Prices a turret's flatpack at the static price of the turret it unpacks into, so a gun is worth the same packed or
/// built. A flatpack's own static price was a fraction of its turret's.
/// </summary>
public sealed class WGFlatpackPriceSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _factory = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FlatpackComponent, PriceCalculationEvent>(OnPrice);
        SubscribeLocalEvent<EstimatedPriceCalculationEvent>(OnEstimatedPrice);
    }

    private void OnPrice(Entity<FlatpackComponent> ent, ref PriceCalculationEvent args)
    {
        if (args.Handled || TurretPrice(ent.Comp.Entity) is not { } price)
            return;

        args.Price = price;
        args.Handled = true;
    }

    private void OnEstimatedPrice(ref EstimatedPriceCalculationEvent args)
    {
        if (args.Handled
            || !args.Prototype.TryGetComponent<FlatpackComponent>(out var flatpack, _factory)
            || TurretPrice(flatpack.Entity) is not { } price)
            return;

        args.Price = price;
        args.Handled = true;
    }

    /// <summary>
    /// The static price of what a flatpack unpacks into, if that is a gun with one; null for anything else, which keeps
    /// the flatpack's own price.
    /// </summary>
    public double? TurretPrice(EntProtoId? built)
    {
        if (built is not { } id
            || !_proto.TryIndex(id, out var proto)
            || !proto.HasComp<GunComponent>(_factory)
            || !proto.TryGetComponent<StaticPriceComponent>(out var price, _factory))
            return null;

        return price.Price;
    }
}
