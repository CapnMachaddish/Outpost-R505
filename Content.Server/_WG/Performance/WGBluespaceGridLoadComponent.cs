using Content.Server._NF.StationEvents.Components;
using Content.Server._NF.StationEvents.Events;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Server._WG.Performance;

/// <summary>The grids a running bluespace event has still to bring in, one step a tick. Gone once the last is in place.</summary>
[RegisterComponent, Access(typeof(BluespaceErrorRule))]
public sealed partial class WGBluespaceGridLoadComponent : Component
{
    /// <summary>A grid to bring in: its file, where it goes and the group whose name and components it takes.</summary>
    public readonly record struct Planned(BluespaceGridSpawnGroup Group, ResPath Path, EntityCoordinates Target);

    public readonly Queue<Planned> Waiting = new();

    /// <summary>The first waiting grid's load, on a paused map of its own.</summary>
    public WGGridLoad? Loading;

    /// <summary>The map each loaded hull is put on, out of everyone's reach, until it moves to the sector complete.</summary>
    public EntityUid? Map;

    /// <summary>The first waiting grid, whole on <see cref="Map"/>; it moves to the sector on the next tick.</summary>
    public EntityUid? Loaded;

    /// <summary>For the log line at the end: how many grids moved in, and the longest load and move in milliseconds.</summary>
    public int Placed;
    public double WorstLoadMs;
    public double WorstMoveMs;
}
