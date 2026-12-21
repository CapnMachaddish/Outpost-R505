using Content.Shared._Crescent.Dispenser;
using Content.Shared.DragDrop;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Robust.Shared.Containers;

namespace Content.Shared._WG.TradeGoods;

/// <summary>Lets a seller, including a borg with no free hands, drag a loose trade crate onto a chute.</summary>
public sealed partial class WGTradeChuteDropSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DispenserComponent, CanDropTargetEvent>(OnCanDrop);
        SubscribeLocalEvent<DispenserComponent, DragDropTargetEvent>(OnDrop);
    }

    private bool CanOffer(EntityUid user, EntityUid crate)
    {
        return HasComp<HandsComponent>(user) && HasComp<WGTradeOriginComponent>(crate)
            && !Transform(crate).Anchored && !_containers.IsEntityOrParentInContainer(crate);
    }

    private void OnCanDrop(Entity<DispenserComponent> ent, ref CanDropTargetEvent args)
    {
        if (args.Handled || !CanOffer(args.User, args.Dragged))
            return;

        args.CanDrop = true;
        args.Handled = true;
    }

    private void OnDrop(Entity<DispenserComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || ent.Comp.Dispensing || !CanOffer(args.User, args.Dragged))
            return;

        args.Handled = _interaction.InteractUsing(args.User, args.Dragged, ent, Transform(ent).Coordinates);
    }
}
