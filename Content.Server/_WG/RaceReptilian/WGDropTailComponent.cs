using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceReptilian;

/// <summary>A body that can let go of its tail to get out of a grab. The action holds the wait between uses.</summary>
[RegisterComponent]
public sealed partial class WGDropTailComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionDropTail";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public TimeSpan RegrowTime = TimeSpan.FromMinutes(20);

    /// <summary>Units of blood it costs, a tenth of an adult's.</summary>
    [DataField]
    public FixedPoint2 BloodCost = 30;

    /// <summary>How long whoever held the body can't take hold of it again.</summary>
    [DataField]
    public TimeSpan SlipTime = TimeSpan.FromSeconds(4);

    /// <summary>What is left on the floor, tinted to the tail's colour.</summary>
    [DataField]
    public EntProtoId Dropped = "WGDroppedTail";

    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg", AudioParams.Default.WithVolume(-4f));
}

/// <summary>
/// A body whose tail is gone. The tail stays among its markings and only its layers are hidden, so nothing about the
/// character changes; removing this gives everything back.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGTailGoneComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan RegrowsAt;

    /// <summary>Whether the tail did the pulling, leaving both hands free.</summary>
    [DataField]
    public bool TailPulled;

    /// <summary>The layers hidden for want of a tail, and not ones something else had hidden already.</summary>
    [DataField]
    public List<HumanoidVisualLayers> Hidden = new();
}

/// <summary>A dropped tail that still twitches.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGTwitchingTailComponent : Component
{
    [DataField]
    public TimeSpan Length = TimeSpan.FromMinutes(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan StopsAt;
}
