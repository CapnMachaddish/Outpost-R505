namespace Content.Server.NPC.Pathfinding;

[Flags]
public enum PathFlags : ushort // WOLFGATE(Numob): a ninth flag, Space
{
    None = 0,

    /// <summary>
    /// Do we have any form of access.
    /// </summary>
    Access = 1 << 0,

    /// <summary>
    /// Can we pry airlocks if necessary.
    /// </summary>
    Prying = 1 << 1,

    /// <summary>
    /// Can stuff like walls be broken.
    /// </summary>
    Smashing = 1 << 2,

    /// <summary>
    /// Can we climb it like a table or railing.
    /// </summary>
    Climbing = 1 << 3,

    /// <summary>
    /// Can we open stuff that requires interaction (e.g. click-open doors).
    /// </summary>
    Interact = 1 << 4,

    // WOLFGATE(Numob): can we shove a loose crate out of the way.
    Shoving = 1 << 5,

    // WOLFGATE(Numob): opt-in, hazard tiles such as lava cost more so the path goes round them.
    AvoidHazards = 1 << 6,

    // WOLFGATE(Numob): opt-in, a closed door nobody opens by hand, bump or pry (a blast door) is a wall.
    SealedDoors = 1 << 7,

    // WOLFGATE(Numob): opt-in, a mob that moves in space may path over open space beside a grid, at a higher cost.
    Space = 1 << 8,
}
