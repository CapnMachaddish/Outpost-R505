using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>
/// The command an outside system, such as an encounter director, has given the mob through
/// <see cref="MobCommandSystem"/>. Added the first time the mob is commanded.
/// </summary>
[RegisterComponent]
public sealed partial class MobCommandComponent : Component
{
    [ViewVariables]
    public MobCommandKind Kind;

    /// <summary>Where a move, retreat or hold goes.</summary>
    [ViewVariables]
    public EntityCoordinates Point = EntityCoordinates.Invalid;

    /// <summary>Whom an attack or follow is about.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>How close to the point or target counts as there.</summary>
    [ViewVariables]
    public float Range;

    /// <summary>Whether the mob fights hostiles on the way, or ignores them until it is there.</summary>
    [ViewVariables]
    public bool Fight;

    /// <summary>When the command runs out. Zero lasts until it is done or cleared.</summary>
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Who gave it, so an issuer clears only its own.</summary>
    [ViewVariables]
    public string? Issuer;

    /// <summary>How much the command outranks another issuer's; see <see cref="MobCommand.Priority"/>.</summary>
    [ViewVariables]
    public int Priority;

    /// <summary>Since when the point has had no path from the mob. Zero while it has one.</summary>
    [ViewVariables]
    public TimeSpan Unreachable;

    /// <summary>Commands a higher-priority one put on hold, the latest last. The latest resumes when the running one ends.</summary>
    [ViewVariables]
    public List<MobSuspendedCommand> Suspended = new();
}

/// <summary>A command put on hold by a higher-priority one, kept to resume.</summary>
public readonly record struct MobSuspendedCommand(
    MobCommandKind Kind,
    EntityCoordinates Point,
    EntityUid? Target,
    float Range,
    bool Fight,
    TimeSpan Until,
    string? Issuer,
    int Priority);

/// <summary>What a commanded mob is told to do.</summary>
public enum MobCommandKind : byte
{
    None,

    /// <summary>Go to the point, then the command is done.</summary>
    Move,

    /// <summary>Go to the point without fighting, then the command is done.</summary>
    Retreat,

    /// <summary>Go to the point and stay there, coming back after any fight.</summary>
    Hold,

    /// <summary>Keep within range of the target.</summary>
    Follow,

    /// <summary>Know where the target is and go after it until it is down.</summary>
    Attack,

    /// <summary>Stop fighting and stand where it is.</summary>
    StandDown,
}

/// <summary>Why a command ended.</summary>
public enum MobCommandEnd : byte
{
    /// <summary>The mob got there, or the attack target is down.</summary>
    Done,

    /// <summary>Its time ran out.</summary>
    Expired,

    /// <summary>Another command took its place.</summary>
    Replaced,

    /// <summary>Its issuer or another system cleared it.</summary>
    Cleared,

    /// <summary>The mob died, the follow target is gone or the point can't be reached.</summary>
    Failed,
}

/// <summary>
/// A command to give a mob. Build one with the static methods. A running command refuses another issuer's of lower
/// <see cref="Priority"/>. Another issuer's of higher priority puts it on hold, and it resumes once that one ends;
/// one of equal priority, or from the same issuer, replaces it.
/// </summary>
public readonly record struct MobCommand(
    MobCommandKind Kind,
    EntityCoordinates Point,
    EntityUid? Target,
    float Range,
    bool Fight,
    TimeSpan Duration,
    string? Issuer,
    int Priority = MobCommand.Director)
{
    /// <summary>A director's or a mob's own routine order: anything else may replace it.</summary>
    public const int Director = 0;

    /// <summary>An encounter's order to its mobs, such as a response team sent after a threat.</summary>
    public const int Encounter = 10;

    /// <summary>A surrender: nothing else moves the mob until it is taken back.</summary>
    public const int Surrender = 100;

    /// <summary>Go to a point, fighting on the way unless <paramref name="fight"/> is off.</summary>
    public static MobCommand MoveTo(EntityCoordinates point, float range = 1.5f, bool fight = true, TimeSpan duration = default, string? issuer = null, int priority = Director)
        => new(MobCommandKind.Move, point, null, range, fight, duration, issuer, priority);

    /// <summary>Go to a point without stopping to fight.</summary>
    public static MobCommand Retreat(EntityCoordinates point, float range = 1.5f, TimeSpan duration = default, string? issuer = null, int priority = Director)
        => new(MobCommandKind.Retreat, point, null, range, false, duration, issuer, priority);

    /// <summary>Hold a point: go there, fight what comes, and come back.</summary>
    public static MobCommand Hold(EntityCoordinates point, float range = 2f, TimeSpan duration = default, string? issuer = null, int priority = Director)
        => new(MobCommandKind.Hold, point, null, range, true, duration, issuer, priority);

    /// <summary>Keep within range of someone.</summary>
    public static MobCommand Follow(EntityUid target, float range = 3f, TimeSpan duration = default, string? issuer = null, int priority = Director)
        => new(MobCommandKind.Follow, EntityCoordinates.Invalid, target, range, true, duration, issuer, priority);

    /// <summary>Go after someone, wherever they are, until they are down.</summary>
    public static MobCommand Attack(EntityUid target, TimeSpan duration = default, string? issuer = null, int priority = Director)
        => new(MobCommandKind.Attack, EntityCoordinates.Invalid, target, 1.5f, true, duration, issuer, priority);

    /// <summary>Stop fighting and stand still.</summary>
    public static MobCommand StandDown(TimeSpan duration = default, string? issuer = null, int priority = Director)
        => new(MobCommandKind.StandDown, EntityCoordinates.Invalid, null, 0f, false, duration, issuer, priority);
}

/// <summary>Raised on a mob when its command ends, for the issuer to follow up.</summary>
[ByRefEvent]
public readonly record struct MobCommandEndedEvent(MobCommandKind Kind, string? Issuer, MobCommandEnd Reason);
