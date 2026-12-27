using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceOni.DrunkenSchool;

/// <summary>Someone who fell flat on purpose. Their next click takes the feet out from under whoever is closest.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGFellFlatComponent : Component
{
    /// <summary>How far they reach from the floor, in tiles.</summary>
    [DataField]
    public float Reach = 1.6f;

    /// <summary>How long they are down themselves, and how long whoever they trip is.</summary>
    [DataField]
    public TimeSpan Down = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan TripTime = TimeSpan.FromSeconds(1);

    [ViewVariables, AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Raised on a body that dodged standing still in a mode that sways. The server puts it on the floor.</summary>
[ByRefEvent]
public readonly record struct WGFellFlatEvent;
