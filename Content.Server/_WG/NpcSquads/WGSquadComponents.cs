using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.NpcSquads;

/// <summary>What a squad has been told to do.</summary>
public enum WGSquadOrder : byte
{
    /// <summary>Stand at its posts and fight from them.</summary>
    Hold,

    /// <summary>Go to the objective together; fight what it meets, then go on.</summary>
    Move,

    /// <summary>Take the objective: bound forward by fire teams under fire and keep coming.</summary>
    Assault,

    /// <summary>Break off and go back to the rally point.</summary>
    Withdraw,
}

/// <summary>What a squad is doing about the enemy right now.</summary>
public enum WGSquadPosture : byte
{
    /// <summary>No enemy in sight: carrying out its order.</summary>
    Calm,

    /// <summary>In a fight where it stands.</summary>
    Contact,

    /// <summary>Advancing by bounds: one fire team moves while the other covers.</summary>
    Bounding,

    /// <summary>One fire team going round the enemy's side while the other holds him.</summary>
    Flanking,

    /// <summary>Falling back to the rally point.</summary>
    Withdrawing,
}

/// <summary>
/// A squad of NPC crewmen that fights as one: a leader, two fire teams, an order and a posture. Lives on an entity of
/// its own.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGSquadComponent : Component
{
    public List<EntityUid> Members = new();

    public EntityUid? Leader;

    /// <summary>The voice its men speak in: lines are wg-squad-(voice)-(kind)-(n), with the common lines beside them.</summary>
    [DataField]
    public string Voice = "common";

    public WGSquadOrder Order = WGSquadOrder.Hold;

    /// <summary>Where a Move or an Assault is going.</summary>
    public EntityCoordinates? Objective;

    /// <summary>Where the men stand while holding, the most important first; survivors close up onto the first ones.</summary>
    public List<EntityCoordinates> Posts = new();

    /// <summary>Where it falls back to.</summary>
    public EntityCoordinates? Rally;

    public WGSquadPosture Posture;

    public TimeSpan PostureSince;

    /// <summary>How many men it set out with: losses are counted against this.</summary>
    public int Strength;

    /// <summary>The losses it had taken when it last broke off: it breaks again only on the same share of who was left.</summary>
    public int BrokeAt;

    /// <summary>The share of its strength it can lose before it breaks off, from 0 to 1.</summary>
    [DataField]
    public float Nerve = 0.6f;

    /// <summary>How readily it goes round an enemy's side instead of trading shots, from 0 to 1.</summary>
    [DataField]
    public float Aggression = 0.6f;

    /// <summary>How far a fire team goes in one bound, in tiles.</summary>
    [DataField]
    public float BoundLength = 7f;

    public TimeSpan NextThink;

    /// <summary>When an enemy was last seen, or last hit one of its men; null until one has.</summary>
    public TimeSpan? ContactAt;

    /// <summary>Where the enemy was last known to be, on the map.</summary>
    public Vector2 EnemyAt;

    public bool EnemyKnown;

    /// <summary>How many enemies its men can see between them.</summary>
    public int EnemiesSeen;

    /// <summary>How many enemies the squad has called out in this fight, so a man only shouts when there are more.</summary>
    public int Called;

    /// <summary>When the squad last had nobody in sight while still fighting; null while it can see someone.</summary>
    public TimeSpan? LostAt;

    /// <summary>Which fire team moves on the next bound.</summary>
    public int MovingTeam;

    public TimeSpan NextBound;

    /// <summary>Whether this fight has had its flanking move.</summary>
    public bool Flanked;

    /// <summary>Whether it has reached its objective.</summary>
    public bool Arrived;

    public TimeSpan NextIdle;

    /// <summary>When each kind of line was last said by anyone in the squad.</summary>
    public Dictionary<string, TimeSpan> Spoken = new();
}

/// <summary>On a crewman who belongs to a squad.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGSquadMemberComponent : Component
{
    public EntityUid Squad;

    /// <summary>His fire team: 0 or 1.</summary>
    public int Team;

    /// <summary>Somewhere he has been ordered to go at once, ahead of any fight he is in.</summary>
    public EntityCoordinates? MoveOrder;

    public TimeSpan MoveUntil;

    /// <summary>How near the ordered spot counts as there.</summary>
    public float MoveRange = 1.2f;

    public TimeSpan NextBark;

    /// <summary>Whom he was fighting when the squad last looked, to call it when they drop.</summary>
    public EntityUid? LastTarget;

    public TimeSpan? LastHit;
}

/// <summary>Raised on a squad when its last man is down. The squad's entity is deleted afterwards.</summary>
[ByRefEvent]
public readonly record struct WGSquadWipedEvent(EntityUid Squad);

/// <summary>Raised on a squad when it reaches the objective of a Move or an Assault.</summary>
[ByRefEvent]
public readonly record struct WGSquadArrivedEvent(EntityUid Squad);

/// <summary>Raised on a squad when it has fallen back to its rally point, or given up trying.</summary>
[ByRefEvent]
public readonly record struct WGSquadWithdrewEvent(EntityUid Squad);
