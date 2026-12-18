using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>A route relative to the spawn grid. An empty route uses module-supplied patrol points.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MobPatrolComponent : Component
{
    /// <summary>Side of a square patrol area, in tiles.</summary>
    [DataField]
    public int AreaSize = 6;

    /// <summary>Pick areas when no route or duty supplies a destination.</summary>
    [DataField] public bool Roam;

    /// <summary>
    /// Roams the rooms of the whole home grid, the least lately walked first, and the leash stretches to the grid.
    /// </summary>
    [DataField] public bool WholeGrid;

    /// <summary>Most areas the grid remembers. The oldest is dropped past this.</summary>
    [DataField]
    public int MaxAreas = 64;

    [DataField] public List<MobPatrolPoint> Route = new();
    [DataField] public MobPatrolMode Mode = MobPatrolMode.Loop;
    [ViewVariables] public EntityCoordinates Origin = EntityCoordinates.Invalid;
    [ViewVariables] public int Index;
    [ViewVariables] public int Direction = 1;
    /// <summary>A stop's deadline, or null until arrival. Map pauses only extend an active wait.</summary>
    [AutoPausedField] public TimeSpan? LeaveAt;
}

/// <summary>Ordered stops at the end. Loop wraps, ping-pong reverses, random excludes the current point.</summary>
public enum MobPatrolMode : byte { Ordered, Loop, PingPong, Random }

/// <summary>Offset in local tiles and time spent at a stop.</summary>
[DataDefinition]
public sealed partial class MobPatrolPoint
{
    [DataField(required: true)] public Vector2 Offset;
    [DataField] public TimeSpan Wait;
}
