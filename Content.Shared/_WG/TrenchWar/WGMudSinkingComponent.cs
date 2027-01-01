using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.TrenchWar;

/// <summary>On something the mud is taking: it goes down out of sight over a few seconds and is then gone.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGMudSinkingComponent : Component
{
    /// <summary>When it began to go down.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Start;

    /// <summary>Seconds until it is under.</summary>
    [DataField, AutoNetworkedField]
    public float Duration = 14f;
}
