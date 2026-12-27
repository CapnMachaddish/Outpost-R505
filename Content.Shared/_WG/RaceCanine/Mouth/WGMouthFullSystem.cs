using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;

namespace Content.Shared._WG.RaceCanine.Mouth;

/// <summary>Keeps masks and headgear off a full mouth. The server's part mutes and starves it.</summary>
public sealed partial class WGMouthFullSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMouthFullComponent, IsEquippingAttemptEvent>(OnEquipAttempt);
    }

    private void OnEquipAttempt(Entity<WGMouthFullComponent> ent, ref IsEquippingAttemptEvent args)
    {
        if (args.EquipTarget != ent.Owner || (args.SlotFlags & (SlotFlags.MASK | SlotFlags.HEAD)) == 0)
            return;

        args.Reason = "wg-canine-mouth-equip";
        args.Cancel();
    }
}
