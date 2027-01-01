using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Weeds;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedXenoWeedsSystem))]
public sealed partial class AffectableByWeedsComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool OnXenoWeeds;

    [DataField, AutoNetworkedField]
    public bool OnFriendlyWeeds;

    /// <summary>Strongest healing among friendly weeds underfoot.</summary>
    [AutoNetworkedField]
    public float WeedHealingMultiplier = 1f;

    [DataField, AutoNetworkedField]
    public bool OnXenoSlowResin;

    [DataField, AutoNetworkedField]
    public bool OnXenoFastResin;
}
