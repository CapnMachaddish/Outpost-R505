using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceOni.HoldDoor;

/// <summary>Someone holding a door up. The client only knows that they are.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHoldingDoorComponent : Component
{
    /// <summary>The door on their shoulders.</summary>
    [ViewVariables]
    public EntityUid Door;

    /// <summary>Whether they have stepped into the gap. The door has to be far enough up first.</summary>
    [ViewVariables]
    public bool InGap;

    /// <summary>When they give up on a door that won't open.</summary>
    [ViewVariables]
    public TimeSpan GiveUp;

    /// <summary>When the door next costs stamina.</summary>
    [ViewVariables]
    public TimeSpan NextStrain;
}
