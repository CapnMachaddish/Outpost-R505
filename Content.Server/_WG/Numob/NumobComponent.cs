using Content.Server.NPC.HTN;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Prototypes;
using System.Numerics;

namespace Content.Server._WG.Numob;

/// <summary>Runs numob on a mob: applies its family and traits and swaps its HTN root, if numob was on as it spawned.</summary>
[RegisterComponent]
public sealed partial class NumobComponent : Component
{
    /// <summary>Traits applied on top of the family's.</summary>
    [DataField]
    public List<ProtoId<MobTraitPrototype>> Traits = new();

    /// <summary>Next check of worn magboots and jetpack, for a mob without EVA gear handling of its own.</summary>
    [ViewVariables]
    public TimeSpan NextEvaToggle;

    /// <summary>Earliest next protest, including after a player drops and grabs this captive again.</summary>
    public TimeSpan NextProtest;

    /// <summary>The last empty planning result traced, and when, so a repeat is written only now and then.</summary>
    [ViewVariables]
    public string? EmptyPlanTrace;

    [ViewVariables]
    public TimeSpan EmptyPlanTraceAt;

    /// <summary>The mob's family. Null picks the highest-priority family that matches the mob.</summary>
    [DataField]
    public ProtoId<MobFamilyPrototype>? Family;

    /// <summary>The HTN root task the mob runs under numob. Null runs its family's root.</summary>
    [DataField]
    public ProtoId<HTNCompoundPrototype>? Root;

    /// <summary>The HTN root task the mob runs, from <see cref="Root"/>, its family or the default. Null while numob doesn't run it.</summary>
    [ViewVariables]
    public ProtoId<HTNCompoundPrototype>? ActiveRoot;

    /// <summary>The family whose traits are applied.</summary>
    [DataField]
    public ProtoId<MobFamilyPrototype>? ActiveFamily;

    /// <summary>Every trait applied, in the order they were merged.</summary>
    [DataField]
    public List<ProtoId<MobTraitPrototype>> ActiveTraits = new();

    /// <summary>Whether the traits' components are on the mob.</summary>
    [DataField]
    public bool TraitsApplied;

    /// <summary>
    /// Names of the components the traits added because the mob lacked them, removed with the traits.
    /// </summary>
    [DataField]
    public List<string> AddedComponents = new();

    /// <summary>
    /// Names of the prototype components the traits overrode, put back from the prototype with the traits, so a mob that
    /// changes family doesn't keep its old family's values.
    /// </summary>
    [ViewVariables]
    public List<string> ReplacedComponents = new();

    /// <summary>Whether the mob is alive and active, and so counted in <c>NumobSystem.Count</c>.</summary>
    [ViewVariables]
    public bool Live;

    [ViewVariables] public float Toughness = 1f;
    public HTNPlanJob? SeenJob;
    public HTNPlan? SeenPlan;

    /// <summary>Whether numob set the HTN vision ranges; the two below are put back when it stops.</summary>
    [ViewVariables]
    public bool VisionSet;

    /// <summary>The blackboard's own vision range before numob set it, null if it had none.</summary>
    [ViewVariables]
    public float? OriginalVision;

    /// <summary>The blackboard's own aggro vision range before numob set it, null if it had none.</summary>
    [ViewVariables]
    public float? OriginalAggroVision;

    /// <summary>Whether numob set NavInteract for door use; <see cref="OriginalNavInteract"/> is put back when it stops.</summary>
    [ViewVariables]
    public bool NavInteractSet;

    /// <summary>The blackboard's own NavInteract before numob set it, null if it had none.</summary>
    [ViewVariables]
    public bool? OriginalNavInteract;

    /// <summary>Whether numob set NavAccess because the mob stands on its own grid, whose doors it opens.</summary>
    [ViewVariables]
    public bool HomeAccessSet;

    /// <summary>Until when an ally is treating the mob, so it holds still instead of starting a calm walk.</summary>
    [ViewVariables]
    public TimeSpan TreatedUntil;

    /// <summary>Set when a mob without senses should replan at once (<c>MobSensesSystem.Rethink</c>); a mob with senses keeps its own.</summary>
    [ViewVariables]
    public bool Rethink;

    /// <summary>The root task the mob ran before numob took it over.</summary>
    [ViewVariables]
    public string? OriginalRoot;

    /// <summary>Whether the mob's family left it on its own root task, so there is none to restore.</summary>
    [ViewVariables]
    public bool KeptRoot;

    /// <summary>Beyond this distance from every living player on its map the mob plans and senses less often. Zero or less turns it off.</summary>
    [DataField]
    public float FarRange = 20f;

    /// <summary>How many plan cooldowns a mob beyond <see cref="FarRange"/> and out of contact waits between replans.</summary>
    [DataField]
    public float FarPlanScale = 2f;

    /// <summary>Ring buffer of the mob's latest decisions.</summary>
    [ViewVariables]
    public MobDecision[] Log = new MobDecision[16];

    /// <summary>The <see cref="Log"/> slot the next decision goes in.</summary>
    [ViewVariables]
    public int LogNext;

    /// <summary>How many times the mob made each kind of decision.</summary>
    [ViewVariables]
    public Dictionary<string, int> Counts = new();
}

/// <summary>One entry in a mob's decision log; an empty slot has no kind.</summary>
public record struct MobDecision(TimeSpan At, string? Kind, Vector2 Position, float Score)
{
    public override string ToString()
    {
        return $"{At.TotalSeconds:F1} {Kind} ({Position.X:F1}, {Position.Y:F1}) {Score:F2}";
    }
}

/// <summary>
/// The decisions numob itself logs, by name. Another module logs its own under a name of its choosing through
/// <see cref="NumobSystem.Log(EntityUid, string, Robust.Shared.Map.MapCoordinates?, float)"/>, without adding here.
/// The pick and fail entries follow the order of CoverPointMode.
/// </summary>
public enum MobDecisionKind : byte
{
    None,
    CoverPick,
    FlankPick,
    ApproachPick,
    FirePick,
    ClearPick,
    WaitPick,
    CoverFail,
    FlankFail,
    ApproachFail,
    FireFail,
    ClearFail,
    WaitFail,
    AdvanceGranted,
    AdvanceRefused,
    NoPath,
    Lost,
    SearchJoin,
    HoldJoin,
    SearchEnd,
    OrderSuppress,
    Reload,
    StandFire,
    Backoff,
    Retreat,
    Morale,
    Patrol,
    Wary,
    Pack,
    Lurk,
    Dormant,
    Haunt,
    FriendlyHit,
    Escape,
    EscapeFail,
    ResistFire,
    Report,
    Responding,
    HiveSend,
    HiveWithdraw,
    HiveScout,
    Found,
    MeleeGuard,
    MeleeParry,
    MeleeStepBack,
    MeleeDodge,
    MeleeClash,
    MeleePunish,
    MeleeFeint,
    MeleeRest,
    HeavyHurt,
    HeavyStopped,
    HeavyWhiffed,
    HeavyDropped,
    HeavyBroken,
    HeavyLapsed,
    PullBackStay,
    PullBackReturn,
    LeaderElected,
    Aid,
    CoverExit,
    Block,
    KnownAgain,
    MeleeItemPunish,
    MeleeGuardBreak,
    MeleeBackstab,
    CoverExitNoRoute,
    Blinded,
    AidCall,
    BlockHold,
    BlastDrop,
    Mercy,
    MercyBroken,
    Disarm,
    Cuff,
    Stash,

    /// <summary>
    /// A flight found nowhere to go. The position is the threat, the score is points tried times 100 plus those
    /// with a path.
    /// </summary>
    NoBolt,
}
