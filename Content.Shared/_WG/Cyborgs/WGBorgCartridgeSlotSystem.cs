using Content.Shared.CartridgeLoader;
using Content.Shared.Containers.ItemSlots;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Keeps the cartridge slot of a cyborg's built-in PDA to the cyborg itself: nobody else plugs one in or pulls it out.
/// </summary>
public sealed partial class WGBorgCartridgeSlotSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGBorgPdaComponent, ItemSlotInsertAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGBorgPdaComponent, ItemSlotEjectAttemptEvent>(OnEjectAttempt);
    }

    private void OnInsertAttempt(Entity<WGBorgPdaComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (IsStranger(ent, args.User, args.Slot))
            args.Cancelled = true;
    }

    private void OnEjectAttempt(Entity<WGBorgPdaComponent> ent, ref ItemSlotEjectAttemptEvent args)
    {
        if (IsStranger(ent, args.User, args.Slot))
            args.Cancelled = true;
    }

    private static bool IsStranger(EntityUid borg, EntityUid? user, ItemSlot slot)
    {
        return user != null && user != borg && slot.ID == CartridgeLoaderComponent.CartridgeSlotId;
    }
}
