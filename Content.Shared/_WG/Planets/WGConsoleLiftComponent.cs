using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Planets;

/// <summary>
/// On a shuttle console whose map or radar was pointed at a planet: the lift its ship would have there, cargo included. A
/// planet's own figure is this over its gravity, so one number serves every world.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGConsoleLiftComponent : Component
{
    /// <summary>Atmosphere thrust over hull weight at one gee; 1 is level flight there. Infinite for a weightless hull.</summary>
    [ViewVariables, AutoNetworkedField]
    public float LiftAtOneGee;

    /// <summary>Server only: when the lift may next be worked out again.</summary>
    [ViewVariables]
    public TimeSpan NextRefresh;
}

/// <summary>Sent while a planet scan is open on a shuttle console, to have <see cref="WGConsoleLiftComponent"/> brought up to date.</summary>
[Serializable, NetSerializable]
public sealed class WGConsoleLiftRequestMessage : BoundUserInterfaceMessage;
