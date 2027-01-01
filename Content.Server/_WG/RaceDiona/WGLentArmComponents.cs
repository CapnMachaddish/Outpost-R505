using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can lend one of its arms to someone who lost theirs, and move it there.</summary>
[RegisterComponent, Access(typeof(WGLendArmSystem))]
public sealed partial class WGArmLenderComponent : Component
{
    [DataField]
    public List<EntProtoId> Actions = new();

    [ViewVariables]
    public List<EntityUid> ActionEntities = new();

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan LendTime = TimeSpan.FromSeconds(10);

    /// <summary>The wait all of an arm's tricks share.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(10);

    /// <summary>How long after its wearer was hurt an arm neither holds on nor lets go.</summary>
    [DataField]
    public TimeSpan HurtWait = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan SlapTime = TimeSpan.FromMinutes(5);

    /// <summary>How long an arm outlives its Diona.</summary>
    [DataField]
    public TimeSpan WitherTime = TimeSpan.FromMinutes(10);

    /// <summary>How long a lost arm takes to grow again, counted in bright light only.</summary>
    [DataField]
    public TimeSpan RegrowTime = TimeSpan.FromMinutes(20);

    [DataField]
    public TimeSpan RegrowInterval = TimeSpan.FromSeconds(10);

    [DataField]
    public EntProtoId Nymph = "WGArmNymph";

    /// <summary>What grows back on each side: an arm, and the hand on it.</summary>
    [DataField]
    public Dictionary<BodyPartSymmetry, EntProtoId> NewArms = new();

    [DataField]
    public Dictionary<BodyPartSymmetry, EntProtoId> NewHands = new();

    [DataField]
    public HashSet<string> WeedKillers = ["WeedKiller", "PlantBGone"];

    [DataField]
    public SoundSpecifier TapSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(-8f));

    /// <summary>Who was asked, and which arm they would get.</summary>
    [ViewVariables]
    public EntityUid? Asked;

    /// <summary>The arm that is out, on someone or on its way home.</summary>
    [ViewVariables]
    public EntityUid? Lent;

    /// <summary>The side whose arm is lost, and how far the new one has grown.</summary>
    [ViewVariables]
    public BodyPartSymmetry? Regrowing;

    [ViewVariables]
    public TimeSpan Regrown;

    [ViewVariables]
    public TimeSpan NextRegrow;

    /// <summary>What was special about the look of that arm on its own body, or null for nothing.</summary>
    [ViewVariables]
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo?> Before = new();

    /// <summary>The markings of the arm that was lent, for one that has to grow new.</summary>
    [ViewVariables]
    public Dictionary<HumanoidVisualLayers, List<Marking>> Markings = new();
}

/// <summary>An arm that belongs to someone else than whoever wears it.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGLendArmSystem))]
public sealed partial class WGLentArmComponent : Component
{
    [ViewVariables]
    public EntityUid Lender;

    [ViewVariables]
    public BodyPartSymmetry Side;

    /// <summary>Who wears it, or the nymph that carries it home.</summary>
    [ViewVariables]
    public EntityUid? Wearer;

    [ViewVariables]
    public EntityUid? Nymph;

    /// <summary>Until when it behaves after a slap.</summary>
    [ViewVariables]
    public TimeSpan BehavesUntil;

    /// <summary>What it holds on to, and until when.</summary>
    [ViewVariables]
    public EntityUid? Held;

    [ViewVariables]
    public TimeSpan HoldsUntil;

    /// <summary>When it dies, once its Diona has.</summary>
    [ViewVariables]
    public TimeSpan? WithersAt;

    /// <summary>It came off, and turns into a nymph once whoever took it off is done.</summary>
    [ViewVariables]
    public bool Loose;

    /// <summary>What hung from it when it came off, and where.</summary>
    [ViewVariables]
    public List<(EntityUid On, string Slot, EntityUid Part)> Hung = new();
}

/// <summary>Someone who wears a Diona's arm.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGLendArmSystem))]
public sealed partial class WGArmWearerComponent : Component
{
    [ViewVariables]
    public EntityUid Arm;

    [ViewVariables]
    public TimeSpan LastHurt = TimeSpan.MinValue;

    /// <summary>What the arm and the hand looked like on this body before, or null for the body's own look.</summary>
    [ViewVariables]
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo?> Before = new();
}

/// <summary>A nymph with an arm in it, on its way back to its Diona.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGLendArmSystem))]
public sealed partial class WGArmNymphComponent : Component
{
    public const string Container = "wg-lent-arm";

    /// <summary>How near its Diona has to be for it to set out by itself, in tiles.</summary>
    [DataField]
    public float WalkRange = 15f;

    [ViewVariables]
    public EntityUid Arm;

    [ViewVariables]
    public bool Walking;
}
