namespace Content.Server._WG.AiStations;

/// <summary>On a station whose mapped AIs have been noted, so that one brought aboard later doesn't count as one.</summary>
[RegisterComponent]
public sealed partial class WGAiStationSeenComponent : Component;

/// <summary>On the brain of an AI that was mapped on a station.</summary>
[RegisterComponent]
public sealed partial class WGAiStationHomeComponent : Component
{
    /// <summary>The station, or the grid of a point of interest that has none. Not saved with a map.</summary>
    public EntityUid Station;
}
