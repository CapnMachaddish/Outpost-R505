using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WalkingSound;

/// <summary>A sound a character's bare feet can make, picked in the character creator.</summary>
[Prototype("wgWalkingSound")]
public sealed partial class WGWalkingSoundPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The name shown in the creator's dropdown.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>The sound of each step, or null for the floor's and species' own.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>Position in the dropdown, lowest first.</summary>
    [DataField]
    public int Order;
}
