using Robust.Shared.GameStates;

namespace Content.Shared._WG.DockingTube;

/// <summary>A door that opens onto a docking tube, and stays shut while the tube isn't out.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(WGDockingHatchSystem))]
public sealed partial class WGDockingHatchComponent : Component
{
    /// <summary>Whether the hatch refuses to open. Not saved: a loaded ship's tube is always in.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Locked = true;
}
