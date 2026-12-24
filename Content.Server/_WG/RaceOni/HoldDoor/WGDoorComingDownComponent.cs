namespace Content.Server._WG.RaceOni.HoldDoor;

/// <summary>A door nobody holds any more. It shuts as soon as the gap is clear.</summary>
[RegisterComponent]
public sealed partial class WGDoorComingDownComponent : Component
{
    /// <summary>When it next tries to shut.</summary>
    [ViewVariables]
    public TimeSpan Next;
}
