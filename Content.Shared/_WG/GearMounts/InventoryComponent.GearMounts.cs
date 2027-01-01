using Content.Shared._WG.GearMounts;

namespace Content.Shared.Inventory;

public sealed partial class InventoryComponent
{
    /// <summary>The slots of the body's gear mounts, the last of <see cref="Slots"/>.</summary>
    [ViewVariables]
    public SlotDefinition[] WgMountSlots = Array.Empty<SlotDefinition>();
}

public sealed partial class SlotDefinition
{
    /// <summary>Whether this is a gear mount's, named after the part of the body that has it.</summary>
    [ViewVariables]
    public bool WgIsMount { get; private set; }

    /// <summary>The slot of a gear mount.</summary>
    public static SlotDefinition WgMount(string name, string display, WGGearMountPrototype type, Vector2i window, Vector2i stripping)
    {
        return new SlotDefinition
        {
            Name = name,
            DisplayName = display,
            TextureName = type.SlotTexture,
            StripTime = type.StripTime,
            SlotFlags = type.IsPocket ? SlotFlags.POCKET : SlotFlags.MOUNT,
            StripHidden = type.IsPocket,
            UIWindowPosition = window,
            StrippingWindowPos = stripping,
            WgIsMount = true,
        };
    }
}
