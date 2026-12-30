using Content.Shared._WG.CargoLoad;
using Content.Shared.Disposal.Components;
using Content.Shared.Item;
using Robust.Shared.Containers;

namespace Content.Shared._WG.TradeGoods;

/// <summary>Keeps full cargo crates out of disposal units, which would otherwise take any number of them.</summary>
public sealed partial class WGCrateDisposalSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<DisposalUnitComponent, ContainerIsInsertingAttemptEvent>(OnInserting);
    }

    /// <summary>Refuses a two-handed load with cargo weight, by whatever way it was sent in.</summary>
    private void OnInserting(Entity<DisposalUnitComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (HasComp<WGCargoMassComponent>(args.EntityUid) && HasComp<MultiHandedItemComponent>(args.EntityUid))
            args.Cancel();
    }
}
