using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceShadekin.DarkHand;

/// <summary>On a Shadekin while it leads someone through the dark by the hand. It walks.</summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState]
public sealed partial class WGDarkLeaderComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Guest;
}
