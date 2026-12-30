using Robust.Shared.GameStates;

namespace Content.Shared._WG.Chimera;

/// <summary>
/// On the action of an <c>ActionGun</c>: the gun's recharge, drawn on the action's button like a cooldown. It blocks
/// nothing, so a gun with a shot left can still fire while it shows.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGActionRechargeComponent : Component
{
    /// <summary>When the shot now recharging started to.</summary>
    [ViewVariables, AutoNetworkedField]
    public TimeSpan Start;

    /// <summary>When it will be ready, or null while the gun is full.</summary>
    [ViewVariables, AutoNetworkedField]
    public TimeSpan? End;
}
