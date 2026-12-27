using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceOni.HoldDoor;

/// <summary>A door someone is holding up. It can't shut while they do.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHeldDoorComponent : Component
{
    /// <summary>Who holds it. Only the server knows.</summary>
    [ViewVariables]
    public List<EntityUid> Holders = new();

    /// <summary>Whether it was down when it was taken hold of, or has tried to shut since, so it comes down once let go.</summary>
    [ViewVariables]
    public bool ComesDown;
}
