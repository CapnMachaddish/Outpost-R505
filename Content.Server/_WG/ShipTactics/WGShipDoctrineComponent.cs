namespace Content.Server._WG.ShipTactics;

/// <summary>
/// How a crew fights its ship beside others: the plays its pack may fly and the numbers behind them. A numob trait puts
/// it on every crewman of a crew profile or of one ship (<c>Resources/Prototypes/_WG/ShipTactics/numob.yml</c>);
/// <see cref="WGShipTacticsSystem"/> reads the pilot's. A crew without one fights by these defaults.
/// </summary>
[RegisterComponent]
public sealed partial class WGShipDoctrineComponent : Component
{
    /// <summary>The plays the pack picks from when this ship leads it, by weight. One it cannot fly is passed over.</summary>
    [DataField]
    public Dictionary<WGTacticPlay, float> Plays = new() { [WGTacticPlay.Encircle] = 1f };

    /// <summary>The least and most seconds a play is flown before the pack picks again.</summary>
    [DataField]
    public float RethinkMin = 40f;

    [DataField]
    public float RethinkMax = 70f;

    /// <summary>Which of the vessels its ships are on the pack fights first.</summary>
    [DataField]
    public WGTacticFocus Focus = WGTacticFocus.Majority;

    /// <summary>
    /// The strength a pack may lose while flying one play before it drops the play for another, and leaves it alone for
    /// two minutes. A lone ship whose shield goes down loses 0.25. 0 flies every play to its end.
    /// </summary>
    [DataField]
    public float AbandonLoss = 0.2f;

    /// <summary>
    /// How many times its own guns a target may have before a lone ship or a pair keeps its distance (the Kite play,
    /// no runs in). 0 never.
    /// </summary>
    [DataField]
    public float StandOffAt = 1.5f;

    /// <summary>
    /// How many seconds a ship under fire from past its own guns' reach tries to close with the attacker at full speed
    /// before it breaks off, if it isn't gaining on it. 0 never breaks off.
    /// </summary>
    [DataField]
    public float CloseTrial = 25f;

    /// <summary>How many seconds it then keeps out of that attacker's reach.</summary>
    [DataField]
    public float BreakTime = 70f;

    /// <summary>The most wolves the pack sends after attackers that stand off outside its fight; never more than half its ships. 0 sends none.</summary>
    [DataField]
    public int Hunters = 1;

    /// <summary>
    /// Packmates that must be in place before the pack attacks a new target; until then every ship shadows it from
    /// <see cref="ShadowRadius"/>. 0 attacks on arrival.
    /// </summary>
    [DataField]
    public int ShadowAllies;

    /// <summary>The most seconds a pack shadows before it attacks with the ships it has.</summary>
    [DataField]
    public float ShadowTime = 25f;

    /// <summary>How far out a pack shadows, as a multiple of its ring.</summary>
    [DataField]
    public float ShadowRadius = 2.2f;

    /// <summary>Whether this ship takes its turn at runs in.</summary>
    [DataField]
    public bool Runs = true;

    /// <summary>The least and most seconds between one run of the pack and the next.</summary>
    [DataField]
    public float RunGapMin = 14f;

    [DataField]
    public float RunGapMax = 22f;

    /// <summary>The hull share under which this ship falls back to recover. 0 never.</summary>
    [DataField]
    public float WithdrawHull = 0.7f;

    /// <summary>Whether this ship also falls back while its shield is down and recharging.</summary>
    [DataField]
    public bool WithdrawOnShield = true;

    /// <summary>The pack's strength under which it gives ground by halves (the Leapfrog play). 0 never.</summary>
    [DataField]
    public float RetreatBelow;

    /// <summary>The strength at which a pack giving ground turns back to the attack.</summary>
    [DataField]
    public float RecoverAbove = 0.75f;

    /// <summary>How long the pack gives ground at most, how long each half covers the other, and the rest before it may again.</summary>
    [DataField]
    public float RetreatTime = 60f;

    [DataField]
    public float SwapTime = 12f;

    [DataField]
    public float RetreatRest = 150f;

    /// <summary>The share of its ships hurt at which a pack of three wolves or more closes into one ring (the Wheel play). 0 never.</summary>
    [DataField]
    public float WheelAt;

    /// <summary>The share of the pack's wolves sent ahead of a target that runs, to head it off. 0 sends none.</summary>
    [DataField]
    public float BlockShare;

    /// <summary>How many of the pack's wolves keep between the target and an unarmed ship of their formation.</summary>
    [DataField]
    public int Screeners;

    /// <summary>What this ship's gunners lay their guns on when it fights as a wolf and as a line ship.</summary>
    [DataField]
    public WGTacticAim WolfAim = WGTacticAim.Engines;

    [DataField]
    public WGTacticAim LineAim = WGTacticAim.Centre;

    /// <summary>The Kite play's distance as a share of the guns' reach.</summary>
    [DataField]
    public float KiteShare = 0.85f;

    /// <summary>
    /// The temperaments a ship of this crew may have, by weight; each ship rolls one the first time it fights and
    /// keeps it. One entry pins it.
    /// </summary>
    [DataField]
    public Dictionary<WGTacticTemper, float> Tempers = new() { [WGTacticTemper.Steady] = 1f };

    /// <summary>The distances a cautious, an aggressive and a reckless ship keeps, as shares of a steady one's.</summary>
    [DataField]
    public float CautiousRange = 1.35f;

    [DataField]
    public float AggressiveRange = 0.75f;

    [DataField]
    public float RecklessRange = 0.65f;

    /// <summary>The hull share under which a reckless ship rams its target. 0 never.</summary>
    [DataField]
    public float RamHull = 0.45f;

    /// <summary>A reckless ship does not ram a hull more than this many times its own size.</summary>
    [DataField]
    public float RamSize = 3f;

    /// <summary>
    /// Whether a line ship picks the side it shows its target: guns that bear, hull between the target and its helm,
    /// engines and shield, and a side not yet shot up. A wolf does the same only while it falls back.
    /// </summary>
    [DataField]
    public bool UsesArmour = true;

    /// <summary>What guns that bear, hull over the vitals and hits already taken count for in picking that side.</summary>
    [DataField]
    public float FacingGuns = 1f;

    [DataField]
    public float FacingArmour = 0.6f;

    [DataField]
    public float FacingWear = 1.2f;

    /// <summary>
    /// How far round the hull it defends, in degrees either way from its own post, a ship holding station shifts to
    /// stand in an attacker's line of fire. 0 never leaves its post.
    /// </summary>
    [DataField]
    public float GuardArc;

    /// <summary>The speed, in m/s, a holding ship shifts its station at.</summary>
    [DataField]
    public float GuardSpeed = 14f;

    /// <summary>
    /// What an attacker's size adds to the damage it has done when the defenders of a hull this crew flies pick whom
    /// to stand against and go for: a line-sized hull counts for 1 plus this.
    /// </summary>
    [DataField]
    public float ThreatSize = 0.5f;
}

/// <summary>A way for a pack to fight one vessel together.</summary>
public enum WGTacticPlay : byte
{
    /// <summary>Wolves circle in rings that turn against each other; line ships stand off.</summary>
    Encircle,

    /// <summary>Every ship holds far out until enough of the pack is in place, then all attack at once.</summary>
    Shadow,

    /// <summary>The wolves split into two wings that close on the target from opposite sides.</summary>
    Pincer,

    /// <summary>The line ships hold one side as the anvil; the wolves strike from the other.</summary>
    HammerAnvil,

    /// <summary>The line ships cross ahead of a target under way, broadsides to its bow; the wolves take its stern.</summary>
    CrossT,

    /// <summary>The wolves hold far out and take turns at fast passes through the target's guns and out again.</summary>
    Slash,

    /// <summary>One wolf holds off the target's bow to keep its eyes forward; the rest work on its stern.</summary>
    Bait,

    /// <summary>Every ship holds at the edge of its own guns' reach.</summary>
    Kite,

    /// <summary>The wolves close into one ring turning one way, each covering the next ship's tail.</summary>
    Wheel,

    /// <summary>Half the pack falls back while the other half covers it, by turns.</summary>
    Leapfrog,
}

/// <summary>How bold one ship's crew is, rolled once from its doctrine.</summary>
public enum WGTacticTemper : byte
{
    /// <summary>Fights by its doctrine's own numbers.</summary>
    Steady,

    /// <summary>Keeps its distance, makes no runs and falls back early.</summary>
    Cautious,

    /// <summary>Fights close, runs in deeper and falls back late.</summary>
    Aggressive,

    /// <summary>Fights closest, never falls back, and rams once its hull is far enough gone.</summary>
    Reckless,
}

/// <summary>How a pack picks its target among the vessels its ships are on.</summary>
public enum WGTacticFocus : byte
{
    /// <summary>The one most of its ships are on.</summary>
    Majority,

    /// <summary>The one worst hurt.</summary>
    Weakest,

    /// <summary>The one with the most guns.</summary>
    Strongest,

    /// <summary>The one nearest the middle of the pack.</summary>
    Nearest,
}

/// <summary>The part of a target a ship's gunners aim for.</summary>
public enum WGTacticAim : byte
{
    /// <summary>The hull, wherever the gunner would aim anyway.</summary>
    Centre,

    /// <summary>The working main thrusters, to stop it.</summary>
    Engines,

    /// <summary>The powered gun nearest the firing ship, to disarm it.</summary>
    Guns,

    /// <summary>Its shuttle console, to leave it with nobody flying.</summary>
    Helm,
}
