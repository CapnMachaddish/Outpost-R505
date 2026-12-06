using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Wolfmed.Wounds;

/// <summary>Until when a worsening internal burn can't lock the patient up again: the last spasm plus a grace.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WolfmedSpasmGraceComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}
