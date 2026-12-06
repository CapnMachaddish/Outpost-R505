using Robust.Shared.GameStates;

namespace Content.Shared._WG.EnergyShield;

/// <summary>
/// On a body whose field just broke: no other emitter forms on it until <see cref="Until"/>, the end of the broken
/// field's cooldown, so a spare is never quicker than waiting for the first one.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGEnergyShieldLockoutComponent : Component
{
    /// <summary>The emitter that broke; it comes back by its own cooldown.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Source;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;
}
