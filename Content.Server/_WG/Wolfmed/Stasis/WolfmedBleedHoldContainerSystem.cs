using Content.Shared._Onyx.Wounds;
using Robust.Shared.Containers;

namespace Content.Server._WG.Wolfmed.Stasis;

/// <summary>Holds a body's bleeding from when it goes into a <see cref="WolfmedBleedHoldContainerComponent"/> until it comes out.</summary>
public sealed partial class WolfmedBleedHoldContainerSystem : EntitySystem
{
    [Dependency] private WolfmedStasisSystem _stasis = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WolfmedBleedHoldContainerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WolfmedBleedHoldContainerComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnInserted(Entity<WolfmedBleedHoldContainerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!HasComp<WoundHostComponent>(args.Entity))
            return;

        EnsureComp<WolfmedBleedHeldComponent>(args.Entity);
        _stasis.RefreshBleeding(args.Entity);
    }

    private void OnRemoved(Entity<WolfmedBleedHoldContainerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TerminatingOrDeleted(args.Entity) || !RemComp<WolfmedBleedHeldComponent>(args.Entity))
            return;

        _stasis.RefreshBleeding(args.Entity);
    }
}
