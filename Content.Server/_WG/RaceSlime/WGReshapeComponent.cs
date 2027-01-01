using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSlime;

/// <summary>A body that can pull its hair into another style and stretch or settle a little, for the round.</summary>
[RegisterComponent]
public sealed partial class WGReshapeComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionReshape";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(15);

    /// <summary>What each change costs in hunger.</summary>
    [DataField]
    public float Hunger = 10f;

    /// <summary>How far the height can move from the character's own, in percent.</summary>
    [DataField]
    public int MaxShift = 10;

    /// <summary>The height the character came with, once it has changed.</summary>
    [ViewVariables]
    public float? OwnHeight;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Voice/Slime/slime_squish.ogg");
}
