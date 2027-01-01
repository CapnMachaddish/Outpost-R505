namespace Content.Server._WG.Numob;

/// <summary>Makes a mob treat allies that are down or dead and can't help themselves.</summary>
[RegisterComponent]
public sealed partial class MobAidComponent : Component
{
    /// <summary>How far the mob looks for an ally to treat.</summary>
    [DataField]
    public float Range = 12f;

    /// <summary>How hurt an ally on its feet must be, with its own treatment failing, to be treated by others.</summary>
    [DataField]
    public float ConsciousHurt = 0.2f;

    /// <summary>A medic goes at once. Others wait <see cref="DeferTime"/> so a medic can take the ally first.</summary>
    [DataField]
    public bool Medic;

    /// <summary>How long a mob that is not a medic waits after it first sees the ally.</summary>
    [DataField]
    public TimeSpan DeferTime = TimeSpan.FromSeconds(3);

    /// <summary>Whether the mob brings dead allies back with a defibrillator.</summary>
    [DataField]
    public bool Revive = true;

    /// <summary>Damage below the death threshold a dead ally is healed to before the defibrillator is used.</summary>
    [DataField]
    public float ReviveMargin = 5f;

    /// <summary>Whether the mob itself can be brought back once dead.</summary>
    [DataField]
    public bool Revivable = true;

    /// <summary>
    /// How far a mob with nothing to treat an ally looks for an item once the fight is over: on the floor, on
    /// furniture, in supply points and on other fallen allies. 0 is its whole home area, or its home grid when it
    /// has no area.
    /// </summary>
    [DataField]
    public float FetchRange;

    /// <summary>Time between two such looks.</summary>
    [DataField]
    public TimeSpan FetchInterval = TimeSpan.FromSeconds(5);

    /// <summary>Whether the mob takes what it needs from a fallen ally's own kit.</summary>
    [DataField]
    public bool TakesFromFallen = true;

    /// <summary>When the mob next looks far for an item, and what the last looks found.</summary>
    [ViewVariables]
    public TimeSpan NextFetch;

    [ViewVariables]
    public EntityUid? FetchedDefib;

    [ViewVariables]
    public EntityUid? FetchedHealing;

    /// <summary>Time between two looks for an ally to treat.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long an ally stays reserved for the mob that treats it.</summary>
    [DataField]
    public TimeSpan ClaimTime = TimeSpan.FromSeconds(20);

    /// <summary>How long an ally stays reserved for the mob on its way to it. Each look renews it.</summary>
    [DataField]
    public TimeSpan SeekClaimTime = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Uses of an item on one ally, or visits that found it out of reach, before the mob gives up on it.
    /// </summary>
    [DataField]
    public int MaxTries = 12;

    /// <summary>Time between two uses that did not start.</summary>
    [DataField]
    public TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>Uses of one item in a row that start nothing, such as a pack for a wound the ally lacks, before the
    /// mob sets that item aside.</summary>
    [DataField]
    public int NoEffectTries = 3;

    [ViewVariables]
    public EntityUid? NoEffectItem;

    [ViewVariables]
    public int NoEffectCount;

    /// <summary>How long a healing item is used on an ally who gets no better before the mob sets it aside.</summary>
    [DataField]
    public TimeSpan FutileTime = TimeSpan.FromSeconds(12);

    /// <summary>How long the mob leaves an ally it gave up on.</summary>
    [DataField]
    public TimeSpan GiveUpTime = TimeSpan.FromSeconds(60);

    /// <summary>Times in a row the mob may set out for one ally without reaching it before it gives up on it.</summary>
    [DataField]
    public int SeekTries = 3;

    /// <summary>
    /// Starts for one ally closer together than this count as one, so a move that fails at once is one try.
    /// </summary>
    [DataField]
    public TimeSpan SeekGap = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Throws a healing item to a hurt ally that has none, when the way to it lies in a hostile's sight.
    /// </summary>
    [DataField]
    public bool Throws;

    /// <summary>Share of its health an ally must have lost before the mob throws it an item.</summary>
    [DataField]
    public float ThrowHurt = 0.4f;

    /// <summary>The mob keeps its items once it has lost more than this share of its own health.</summary>
    [DataField]
    public float ThrowOwnHurt = 0.2f;

    /// <summary>The farthest ally the mob throws an item to.</summary>
    [DataField]
    public float ThrowRange = 7f;

    /// <summary>The wait between two throws.</summary>
    [DataField]
    public TimeSpan ThrowCooldown = TimeSpan.FromSeconds(20);

    public TimeSpan NextThrow;
    public TimeSpan NextThrowCheck;
    public bool ThrowReady;

    /// <summary>Whether the mob calls for help over its comms for an ally it has nothing to treat with.</summary>
    [DataField]
    public bool CallsForAid = true;

    /// <summary>The wait between two such calls.</summary>
    [DataField]
    public TimeSpan CallCooldown = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a mob that heard a call counts the ally as one of its own to treat, whatever the range.
    /// </summary>
    [DataField]
    public TimeSpan CallTime = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How long a mob with nothing on it to treat an ally waits for a medic it called before it goes to fetch an
    /// item itself. Zero has it fetch at once.
    /// </summary>
    [DataField]
    public TimeSpan MedicWait = TimeSpan.FromSeconds(20);

    public TimeSpan NextCall;

    /// <summary>Whether the mob looks far for an item to treat an ally with when it has none.</summary>
    [DataField]
    public bool Fetches = true;

    /// <summary>Allies the mob was called to, until when.</summary>
    public Dictionary<EntityUid, TimeSpan> Called = new();

    /// <summary>The ally the mob last set out for, and how many times in a row.</summary>
    public EntityUid? Seeking;
    public int SeekCount;
    public TimeSpan LastSeek;

    public TimeSpan NextCheck;
    public EntityUid? Patient;

    /// <summary>The ally the tries count for, how many, and when the last one was.</summary>
    public EntityUid? Treating;
    public int Tries;
    public TimeSpan LastTry;
    public TimeSpan NextTry;

    /// <summary>When the mob first and last saw each ally that needs treating.</summary>
    public Dictionary<EntityUid, (TimeSpan First, TimeSpan Last)> Seen = new();

    /// <summary>Allies the mob gave up on, and until when.</summary>
    public Dictionary<EntityUid, TimeSpan> GaveUp = new();

    /// <summary>How often in a row the mob gave up on each ally, so each give-up lasts twice the one before.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, int> GiveUps = new();

    /// <summary>Failed walks and out-of-reach visits per ally, counted apart so switching patients resets nothing.</summary>
    public Dictionary<EntityUid, int> Misses = new();
}
