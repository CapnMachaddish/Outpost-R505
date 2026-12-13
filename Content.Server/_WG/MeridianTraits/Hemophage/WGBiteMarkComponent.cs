using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>A body that was bitten or fed from lately: a mark shows up close until <see cref="Until"/>.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGBiteMarkComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The mark shows on examine from no further than this, in tiles.</summary>
    [DataField]
    public float ExamineRange = 1.5f;
}
