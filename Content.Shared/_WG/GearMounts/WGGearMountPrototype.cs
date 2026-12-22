using Content.Shared._WG.BodyRig;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.GearMounts;

/// <summary>
/// A way a part of a custom body can carry gear: what the slot is called and looks like. Which items fit is up to the
/// items (<see cref="WGMountGearComponent"/>). Custom bodies are saved with the id.
/// </summary>
[Prototype("wgGearMount")]
public sealed partial class WGGearMountPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>What it is for, shown where it is chosen.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>The picture of the empty slot, as an inventory template's.</summary>
    [DataField]
    public string SlotTexture = "pocket";

    [DataField]
    public TimeSpan StripTime = TimeSpan.FromSeconds(3);

    /// <summary>Whether it is a pocket: it takes what a pocket does, hides it from a search as one does, and draws nothing.</summary>
    public bool IsPocket => ID == BodyRigRules.PocketMount;

    /// <summary>Gear that fits, worn by the character studio's dolls. Every mount but a pocket needs one.</summary>
    [DataField]
    public EntProtoId? Sample;

    /// <summary>How that gear looks worn, for placing it. Drawn in the middle of its frame.</summary>
    [DataField]
    public SpriteSpecifier.Rsi? SampleSprite;
}
