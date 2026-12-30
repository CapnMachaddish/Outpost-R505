using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceFeroxi.BloodTaste;

/// <summary>A tongue that picks blood out of the sea.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGBloodTasterComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionTasteWater";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How far it reaches, in tiles.</summary>
    [DataField]
    public float Range = 20f;

    [DataField]
    public TimeSpan Wait = TimeSpan.FromSeconds(10);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;
}
