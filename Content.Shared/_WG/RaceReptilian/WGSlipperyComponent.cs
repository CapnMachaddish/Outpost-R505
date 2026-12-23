using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceReptilian;

/// <summary>A body that just slipped out of a hold: the one who held it can't take hold of it again for a moment.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGSlipperyComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Holder;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;
}
