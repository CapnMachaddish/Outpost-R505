using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceSynth.Software;

/// <summary>Batch runs on this body: a finished job is done again on the next matching thing in reach.</summary>
[RegisterComponent]
public sealed partial class WGBatchComponent : Component
{
    /// <summary>Most jobs one click gives, the clicked one included.</summary>
    [DataField]
    public int MaxJobs = 12;

    /// <summary>Things tried for the next job before it gives up.</summary>
    [DataField]
    public int MaxTries = 3;

    /// <summary>Pause between a finished job and the next.</summary>
    [DataField]
    public TimeSpan Pause = TimeSpan.FromSeconds(0.25);

    /// <summary>How far the Synth can shift before it counts as moving, in tiles.</summary>
    [DataField]
    public float Shift = 0.3f;

    /// <summary>A hit that does at least this much stops it.</summary>
    [DataField]
    public float HurtThreshold = 1f;
}

/// <summary>Batch at work: there from the clicked job until the run stops.</summary>
[RegisterComponent]
public sealed partial class WGBatchRunComponent : Component
{
    [ViewVariables]
    public EntityUid Used;

    [ViewVariables]
    public EntProtoId Kind;

    /// <summary>Class name of the job's do-after event.</summary>
    [ViewVariables]
    public string Event = string.Empty;

    /// <summary>What the target was like before the job; the next one has to be the same.</summary>
    [ViewVariables]
    public WGBatchCondition Condition;

    [ViewVariables]
    public EntityCoordinates At;

    /// <summary>Where the last target stood, so the run goes along a row.</summary>
    [ViewVariables]
    public Vector2 LastSpot;

    [ViewVariables]
    public int Done;

    /// <summary>The running do-after, or null between two.</summary>
    [ViewVariables]
    public ushort? Job;

    /// <summary>What was clicked for the next job, until that job begins.</summary>
    [ViewVariables]
    public EntityUid? Clicked;

    /// <summary>Clicks in a row that came to nothing.</summary>
    [ViewVariables]
    public int Tries;

    [ViewVariables]
    public TimeSpan Next;

    [ViewVariables]
    public HashSet<EntityUid> Seen = new();
}

/// <summary>How far along a thing is, for telling whether another one needs the same job.</summary>
public readonly record struct WGBatchCondition(bool Anchored, bool Welded, bool Damaged, string Graph, string Node, int Step);

/// <summary>Two hands runs on this body: a job goes on in one hand while the other does a second.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGTwoHandsComponent : Component
{
    /// <summary>What both jobs' times are multiplied by.</summary>
    [DataField]
    public float Multiplier = 1.5f;

    /// <summary>The jobs slowed now.</summary>
    [ViewVariables]
    public HashSet<ushort> Slowed = new();

    /// <summary>Each running job's own length, for one that repeats.</summary>
    [ViewVariables]
    public Dictionary<ushort, TimeSpan> Lengths = new();
}

/// <summary>Heat routing runs on this body: overclock heat goes into a limb and not the chest.</summary>
[RegisterComponent]
public sealed partial class WGHeatRoutingComponent : Component
{
    [ViewVariables]
    public EntityUid? Limb;

    /// <summary>Overheating at which the limb is ruined and takes no more.</summary>
    [DataField]
    public float Limit = 45f;

    /// <summary>
    /// How long after its last heat no limb takes any, unless the same one has taken it at every overclock tick since. Longer than the
    /// chest lasts, so going round the limbs wins no time.
    /// </summary>
    [DataField]
    public TimeSpan Rest = TimeSpan.FromMinutes(3);

    /// <summary>Severity of the burnt-out servo that leaves behind.</summary>
    [DataField]
    public float Ruin = 60f;
}

/// <summary>Brownout runs on this body: it draws a fraction of its power while it stays still.</summary>
[RegisterComponent]
public sealed partial class WGBrownoutComponent : Component
{
    [DataField]
    public float Share = 0.25f;

    [ViewVariables]
    public EntityCoordinates Last;

    [ViewVariables]
    public bool Still;
}
