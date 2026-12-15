using Robust.Shared.GameStates;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Caverns;

/// <summary>Stops voluntary movement during a stair crossing. Only the server times the step.</summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGCavernCrossingComponent : Component
{
    /// <summary>Map where the crossing began.</summary>
    public EntityUid Source;

    /// <summary>Stair tile where the crossing began.</summary>
    public Vector2i Tile;

    /// <summary>Earliest time the walker can change maps.</summary>
    public TimeSpan Ready;

    /// <summary>Last physics tick spent at this crossing.</summary>
    public GameTick LastTick;
}
