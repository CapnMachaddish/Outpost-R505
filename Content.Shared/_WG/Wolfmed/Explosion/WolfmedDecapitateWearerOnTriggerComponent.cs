using Content.Shared.Inventory;

namespace Content.Shared._WG.Wolfmed.Explosion;

/// <summary>A worn explosive, such as a bomb collar, that takes its wearer's head when it triggers.</summary>
[RegisterComponent]
public sealed partial class WolfmedDecapitateWearerOnTriggerComponent : Component
{
    /// <summary>The slots it must be worn in to take the head.</summary>
    [DataField]
    public SlotFlags Slots = SlotFlags.NECK;
}
