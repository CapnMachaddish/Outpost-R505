using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceReptilian;

/// <summary>A body whose skin goes dull now and then and can be shed in one piece.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGShedSkinComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionShedSkin";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How long a skin lasts before it can be shed.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(60);

    [DataField]
    public TimeSpan ShedTime = TimeSpan.FromSeconds(20);

    /// <summary>How long the new skin stays thin.</summary>
    [DataField]
    public TimeSpan FreshTime = TimeSpan.FromMinutes(5);

    [DataField]
    public EntProtoId Skin = "WGShedSkin";

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;

    /// <summary>Whether the skin has gone dull and its owner was told.</summary>
    [DataField]
    public bool Dull;
}

/// <summary>A body in a new, thin skin that lets more heat out.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGFreshSkinComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndsAt;

    /// <summary>The heat the body loses, as a share of the usual loss.</summary>
    [DataField]
    public float CoolingCoefficient = 1.25f;
}

/// <summary>A skin that can be hung on a wall.</summary>
[RegisterComponent]
public sealed partial class WGHangableSkinComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Hung;

    [DataField]
    public TimeSpan HangTime = TimeSpan.FromSeconds(2);
}

/// <summary>A skin hanging on a wall, taken down with an empty hand.</summary>
[RegisterComponent]
public sealed partial class WGHungSkinComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Item;
}
