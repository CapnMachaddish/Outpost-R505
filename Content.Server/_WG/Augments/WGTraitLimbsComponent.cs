using Content.Shared._WG.Augments;

namespace Content.Server._WG.Augments;

/// <summary>Notes which limbs of a body a trait put in, so they can be drawn in the styles its profile picked.</summary>
[RegisterComponent, Access(typeof(WGAugmentSystem))]
public sealed partial class WGTraitLimbsComponent : Component
{
    [DataField]
    public HashSet<WGAugmentSlot> Slots = new();
}
