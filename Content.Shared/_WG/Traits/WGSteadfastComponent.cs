using Content.Shared._NF.Cloning;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Traits;

/// <summary>
/// The Steadfast trait: the most that being hurt slows the body, whatever its own SlowOnDamage says. A body that is
/// slowed less than this by itself keeps its own value.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSteadfastComponent : Component, ITransferredByCloning
{
    /// <summary>Total damage, and the share of its speed the body still has from there on.</summary>
    [DataField(required: true), AutoNetworkedField]
    public Dictionary<FixedPoint2, float> SpeedModifierThresholds = new();
}
