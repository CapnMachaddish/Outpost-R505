using System.Numerics;

namespace Content.Server._WG.Unstuck;

/// <summary>Where a player was when they last weren't stuck in anything, so that is the side they come out on.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGClearSpotComponent : Component
{
    /// <summary>That place.</summary>
    [ViewVariables]
    public WGClearSpot Clear = new();

    /// <summary>
    /// Where they were at the last look, if they didn't seem stuck. Physics notices a step late, so it isn't trusted until
    /// they still don't at the next.
    /// </summary>
    [ViewVariables]
    public WGClearSpot Unsure = new();

    /// <summary>Since when they have been inside something solid, or null when they aren't.</summary>
    [ViewVariables]
    public TimeSpan? StuckSince;

    /// <summary>When they may next be freed without asking.</summary>
    [ViewVariables]
    public TimeSpan NextFree;
}

/// <summary>A place where a player wasn't stuck in anything.</summary>
public sealed class WGClearSpot
{
    /// <summary>
    /// The place, as seen from the grid they were on or, if they were in space, from each grid near enough to hit them.
    /// </summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, Vector2> Spots = new();

    /// <summary>The map it was on, or null if they haven't been seen not stuck.</summary>
    [ViewVariables]
    public EntityUid? Map;

    /// <summary>Whether it was in space.</summary>
    [ViewVariables]
    public bool Space;
}
