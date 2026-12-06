using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CodaSites;

/// <summary>
/// One of the sites' people: it keeps a round of stops near its post, does something at each, talks while visitors
/// are near, and is put back at its post if it ever leaves its grid.
/// </summary>
[RegisterComponent]
public sealed partial class WGCodaRoutineComponent : Component
{
    /// <summary>Fluent prefix of what it says unprompted: "prefix-1", "prefix-2"...</summary>
    [DataField]
    public string? Lines;

    /// <summary>Prefix of lines that take a { $name } from this round.</summary>
    [DataField]
    public string? NameLines;

    [DataField]
    public float NameChance = 0.25f;

    /// <summary>Whether those names include the living as well as the dead.</summary>
    [DataField]
    public bool NamesLiving;

    /// <summary>Prefix of what it says to each visitor once, by { $name }.</summary>
    [DataField]
    public string? Greets;

    /// <summary>Prefix of what it says to a wounded visitor.</summary>
    [DataField]
    public string? Hurt;

    /// <summary>Prefix of lines traded with another of its kind nearby: "prefix-a-1" is answered by "prefix-b-1".</summary>
    [DataField]
    public string? Exchange;

    /// <summary>
    /// Prefix of its answers to what visitors say. "prefix-topic-keys" lists a topic's words and phrases and
    /// "prefix-topic-1"... are its answers, told to each visitor in order. Besides the topics: "names-dead" and
    /// "names-living" (someone from this round is named, { $other }), "yes" and "no" (to something it just asked),
    /// "more" (more of the last topic), "again" (a topic they have heard out), "unknown" (a question it has no topic
    /// for), "other" (anything else) and "address-keys" (what it is called).
    /// </summary>
    [DataField]
    public string? Answers;

    [DataField]
    public List<string> Topics = new();

    /// <summary>Whether it turns to whoever it speaks to. The Echo's figures don't.</summary>
    [DataField]
    public bool Notices = true;

    /// <summary>Whether what it wears can't be taken off it.</summary>
    [DataField]
    public bool Keeps;

    /// <summary>How near a visitor must be for it to talk.</summary>
    [DataField]
    public float Range = 7f;

    /// <summary>How near a speaker must be for it to answer.</summary>
    [DataField]
    public float Hears = 4f;

    /// <summary>How near a visitor must be for it to go about its round at all.</summary>
    [DataField]
    public float Wake = 28f;

    /// <summary>Seconds between unprompted lines.</summary>
    [DataField]
    public int MinPause = 45;

    [DataField]
    public int MaxPause = 90;

    /// <summary>Walking speed, in tiles a second.</summary>
    [DataField]
    public float Speed = 1.3f;

    /// <summary>How far from its post its round may take it, in tiles.</summary>
    [DataField]
    public float Roam = 6f;

    /// <summary>Its round, kept in order.</summary>
    [DataField]
    public List<WGCodaRoutineStop> Stops = new();

    /// <summary>What it turns to at its post: where the machine it worked at stood.</summary>
    [ViewVariables]
    public EntityCoordinates? Faces;

    [ViewVariables]
    public bool Settled;

    /// <summary>The grid it keeps to: the one it was put on until it settles, then the one it settled on.</summary>
    [ViewVariables]
    public EntityUid Grid;

    /// <summary>The tile it was first set down on.</summary>
    [ViewVariables]
    public Vector2i Post;

    /// <summary>The last stop it reached: where it is put back.</summary>
    [ViewVariables]
    public Vector2i Safe;

    /// <summary>The stop it is at or walking to; -1 before its first.</summary>
    [ViewVariables]
    public int Stop = -1;

    /// <summary>The tiles still to walk.</summary>
    [ViewVariables]
    public List<Vector2i> Path = new();

    /// <summary>What it stands by at each stop, found once.</summary>
    [ViewVariables]
    public List<List<EntityUid>> Targets = new();

    [ViewVariables]
    public EntityUid? Focus;

    [ViewVariables]
    public TimeSpan StayUntil;

    [ViewVariables]
    public TimeSpan WalkUntil;

    [ViewVariables]
    public TimeSpan NextDoor;

    [ViewVariables]
    public TimeSpan NextLine;

    [ViewVariables]
    public TimeSpan NextAnswer;

    /// <summary>What it has been called over to, in place of its next stop, and what it says on getting there.</summary>
    [ViewVariables]
    public EntityUid? Summoned;

    [ViewVariables]
    public string? SummonLine;

    /// <summary>True while it is on its way to what called it.</summary>
    [ViewVariables]
    public bool Called;

    /// <summary>Stops in a row it found no way to.</summary>
    [ViewVariables]
    public int Lost;

    [ViewVariables]
    public string? LastLine;

    [ViewVariables]
    public HashSet<NetUserId> Met = new();

    /// <summary>How many of a topic's answers each visitor has heard.</summary>
    [ViewVariables]
    public Dictionary<(NetUserId User, string Topic), int> Told = new();

    /// <summary>What each visitor was last talking to it about, and when.</summary>
    [ViewVariables]
    public Dictionary<NetUserId, (string? Topic, TimeSpan When)> Thread = new();

    /// <summary>When it last asked something.</summary>
    [ViewVariables]
    public TimeSpan? Asked;
}

/// <summary>One stop on a round: where to stand, what to do there and for how long.</summary>
[DataDefinition]
public sealed partial class WGCodaRoutineStop
{
    /// <summary>Stand beside one of these. With none, the stop is its own post, or anywhere near it if it wanders.</summary>
    [DataField]
    public List<EntProtoId> At = new();

    [DataField]
    public bool Wander;

    /// <summary>Fluent prefix of what it is seen doing here.</summary>
    [DataField]
    public string? Emotes;

    /// <summary>Prefix of what it says here, in place of its usual lines.</summary>
    [DataField]
    public string? Lines;

    /// <summary>Seconds it stays.</summary>
    [DataField]
    public int MinStay = 15;

    [DataField]
    public int MaxStay = 40;
}
