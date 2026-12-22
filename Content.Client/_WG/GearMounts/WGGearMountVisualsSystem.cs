using Content.Shared._WG.GearMounts;
using Content.Shared.Clothing;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;

namespace Content.Client._WG.GearMounts;

/// <summary>Draws gear worn on a mount from its own sprite. BodyRig puts it where the mount is.</summary>
public sealed partial class WGGearMountVisualsSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMountGearComponent, GetEquipmentVisualsEvent>(OnGetVisuals);
    }

    private void OnGetVisuals(Entity<WGMountGearComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        // What is in a pocket isn't seen, mount gear included.
        if (!_inventory.TryGetSlot(args.Equipee, args.Slot, out var slot) || !slot.WgIsMount || slot.SlotFlags == SlotFlags.POCKET
            || !TryComp<SpriteComponent>(ent, out var sprite) || sprite.BaseRSI is not { } rsi)
        {
            return;
        }

        args.Layers.Add(($"{args.Slot}-gear", new PrototypeLayerData { RsiPath = rsi.Path.ToString(), State = ent.Comp.State }));
    }
}
