using Robust.Shared.Map;
using Robust.Shared.Timing;
using System.Numerics;

namespace Content.Server._WG.Numob;

/// <summary>What a mob sees, hears and remembers of hostiles, alerts and allies.</summary>
[RegisterComponent]
public sealed partial class MobSensesComponent : Component
{
    /// <summary>How far the mob's alert reaches allies. Zero or less turns alerting off.</summary>
    [DataField]
    public float AlertRange = 10f;

    /// <summary>How far the mob hears a loud sound in the open. Zero or less turns hearing off.</summary>
    [DataField]
    public float HearingRange = 15f;

    /// <summary>Whether the mob leaves a hostile that has surrendered alone.</summary>
    [DataField]
    public bool SparesSurrendered = true;

    /// <summary>Whether the loud noise of a fighting ally tells the mob who that ally fights.</summary>
    [DataField]
    public bool HearAllies = true;

    /// <summary>Above zero, replaces the HTN vision and aggro ranges.</summary>
    [DataField]
    public float VisionRange;

    /// <summary>A hostile stealthed past this is not seen.</summary>
    [DataField]
    public float StealthThreshold = 0.5f;

    /// <summary>Hold targets in unsafe air or pending blast areas instead of pursuing them.</summary>
    [DataField]
    public bool SafePursuit;

    /// <summary>Which allies hear the mob's alert.</summary>
    [DataField]
    public MobAlertMode AlertMode;

    /// <summary>Range for counting allies and passing glances on.</summary>
    [DataField]
    public float AllyRange = 8f;

    /// <summary>Seconds between idle glances, from min to max. A max of zero turns glances off.</summary>
    [DataField]
    public float GlanceMin = 15f;

    /// <summary>Most seconds between idle glances.</summary>
    [DataField]
    public float GlanceMax = 25f;

    /// <summary>How far the mob looks for something to glance at.</summary>
    [DataField]
    public float GlanceRange = 8f;

    /// <summary>How recent an ally's glance must be for the mob to look the same way.</summary>
    [DataField]
    public TimeSpan GlanceFollow = TimeSpan.FromSeconds(3);

    /// <summary>How long the mob remembers who attacked it.</summary>
    [DataField]
    public TimeSpan ThreatMemory = TimeSpan.FromSeconds(6);

    /// <summary>How long an alert lasts.</summary>
    [DataField]
    public TimeSpan AlertMemory = TimeSpan.FromSeconds(20);

    /// <summary>How long the mob remembers a hostile after last seeing it.</summary>
    [DataField]
    public TimeSpan HostileMemory = TimeSpan.FromSeconds(15);

    /// <summary>Shortest time between two alerts the mob sends, and between two loud sounds it reacts to.</summary>
    [DataField]
    public TimeSpan AlertCooldown = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long a mob in a fight, fleeing, away from home or looting stays awake after the last player left its range.
    /// </summary>
    [DataField]
    public TimeSpan AwakeLinger = TimeSpan.FromSeconds(30);

    /// <summary>When a player was last in the mob's sleep range.</summary>
    [ViewVariables]
    public TimeSpan PlayerNearAt;

    /// <summary>
    /// Low energy: how long a mob with no player near and nothing going on waits between two plan steps. It keeps its
    /// plan and its walk meanwhile.
    /// </summary>
    [DataField]
    public TimeSpan LowEnergyThink = TimeSpan.FromSeconds(0.5);

    /// <summary>Low energy: how many times slower the mob's other numob checks run, such as its sense passes.</summary>
    [DataField]
    public int LowEnergySlowdown = 3;

    /// <summary>Whether the mob is in low energy, as the last sleep pass left it.</summary>
    [ViewVariables]
    public bool LowEnergy;

    /// <summary>Low energy: when the mob last thought and when it may think next.</summary>
    [ViewVariables]
    public TimeSpan LastThink;

    [ViewVariables]
    public TimeSpan NextThink;

    /// <summary>Low energy: the tick this was last decided on, whether it thought then, and its time.</summary>
    [ViewVariables]
    public GameTick ThinkTick;

    [ViewVariables]
    public bool ThinkGranted;

    [ViewVariables]
    public float ThinkElapsed;

    /// <summary>Low energy: the tick the mob was last steered on, between which it holds its course.</summary>
    [ViewVariables]
    public GameTick SteeredTick;

    /// <summary>How loud a loud sound must be to get a resting mob up.</summary>
    [DataField]
    public float RestWakeLoudness = 1f;

    /// <summary>Time from the sound to the resting mob getting up.</summary>
    [DataField]
    public TimeSpan RestWakeDelay = TimeSpan.FromSeconds(2);

    /// <summary>The mob rests in a bed: it sees nothing, and gets up when hurt or on a loud sound.</summary>
    [ViewVariables]
    public bool Resting;

    /// <summary>When a resting mob that heard a sound gets up. Zero while nothing woke it.</summary>
    [ViewVariables]
    public TimeSpan RestWakeAt;

    /// <summary>Where the sound that woke a resting mob came from.</summary>
    [ViewVariables]
    public MapCoordinates RestWakeOrigin;

    /// <summary>When a calm mob next looks for bodies and open doors.</summary>
    [ViewVariables]
    public TimeSpan NextFind;

    /// <summary>Time between sense passes while the mob has no hostile or alert.</summary>
    [DataField]
    public TimeSpan SenseInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>Seconds between plans while the mob has no hostile or alert. 0 keeps the mob's own plan rate.</summary>
    [DataField]
    public float CalmPlanInterval;

    /// <summary>The longest a mob with a hostile or an alert and no plan waits for its next plan, in seconds.</summary>
    [DataField]
    public float IdlePlanInterval = 0.1f;

    /// <summary>
    /// The mob's own seconds between plans, used while it has a hostile or an alert. 0 until first read.
    /// </summary>
    [ViewVariables]
    public float OwnPlanInterval;

    /// <summary>Whether a calm mob's paths may go through obstacles it has to break, such as windows.</summary>
    [DataField]
    public bool CalmSmash;

    /// <summary>
    /// Whether the mob's paths went through breakable obstacles before numob touched them. Null until read.
    /// </summary>
    [ViewVariables]
    public bool? OwnSmash;

    /// <summary>Whether the mob's paths go through breakable obstacles right now.</summary>
    [ViewVariables]
    public bool Smashing;

    /// <summary>
    /// Seconds a walking mob may stay within <see cref="StuckDistance"/> before it gives the walk up. 0 is off.
    /// </summary>
    [DataField]
    public float StuckTime = 6f;

    /// <summary>How far a walking mob has to get in <see cref="StuckTime"/> to count as moving.</summary>
    [DataField]
    public float StuckDistance = 0.75f;

    /// <summary>A mob this close to where it walks to is not counted as stuck.</summary>
    [DataField]
    public float StuckNear = 1.5f;

    /// <summary>Seconds a mob that gave a walk up keeps its paths round breakable obstacles.</summary>
    [DataField]
    public float StuckDetour = 30f;

    /// <summary>
    /// Whether the walk the mob is on is at walking speed, set by the task that picked where it goes.
    /// </summary>
    [ViewVariables]
    public bool Walk;

    [ViewVariables]
    public Vector2 StuckPosition;

    [ViewVariables]
    public TimeSpan StuckSince;

    /// <summary>When the trace next notes the obstacle the mob breaks through.</summary>
    [ViewVariables]
    public TimeSpan NextBreakTrace;

    [ViewVariables]
    public TimeSpan NextStuckCheck;

    /// <summary>Until when the mob's paths stay round breakable obstacles after a walk it gave up.</summary>
    [ViewVariables]
    public TimeSpan DetourUntil;

    /// <summary>Degrees of the cone around the mob's facing in which it notices hostiles. 0 is all round.</summary>
    [DataField]
    public float VisionAngle = 200f;

    /// <summary>
    /// Degrees the mob may be off the way it wants to face before it turns. Every turn is sent to each client in
    /// view, so tracking a target tick by tick costs traffic. 0 turns it every time.
    /// </summary>
    [DataField]
    public float FaceTolerance = 3f;

    /// <summary>A hostile this close is noticed whichever way the mob faces.</summary>
    [DataField]
    public float CloseRange = 2.5f;

    /// <summary>Seconds of clear sight to notice a hostile beside the mob.</summary>
    [DataField]
    public float NoticeNear = 0.3f;

    /// <summary>Seconds of clear sight to notice a hostile at the edge of the mob's vision.</summary>
    [DataField]
    public float NoticeFar = 1.2f;

    /// <summary>Awareness at which the mob goes to look. At 1 the hostile is known.</summary>
    [DataField]
    public float SuspectAt = 0.35f;

    /// <summary>How long the mob stays tense after a search that found nothing, a body or a lost hostile.</summary>
    [DataField]
    public TimeSpan TenseTime = TimeSpan.FromSeconds(120);

    /// <summary>What the time to notice a hostile is multiplied by while the mob is tense.</summary>
    [DataField]
    public float TenseNotice = 0.6f;

    /// <summary>How long any harm, with an attacker or none, counts the mob as busy and out of low energy.</summary>
    [DataField]
    public TimeSpan HarmAwake = TimeSpan.FromSeconds(10);

    /// <summary>The mob counts as busy from harm until this time.</summary>
    [ViewVariables]
    public TimeSpan HarmedUntil;

    /// <summary>The mob is tense until this time.</summary>
    [ViewVariables]
    public TimeSpan TenseUntil;

    /// <summary>Awareness lost per second while the hostile is not in sight.</summary>
    [DataField]
    public float AwarenessDecay = 0.4f;

    /// <summary>
    /// Sight score multiplier for a hostile in pitch dark, rising to 1 as the light on it reaches <see cref="WellLit"/>.
    /// </summary>
    [DataField]
    public float DarkFactor = 0.5f;

    /// <summary>
    /// How far, in tiles, the mob sees a hostile no light falls on, growing to its full sight range at
    /// <see cref="WellLit"/>. At or above the sight range, the mob sees in the dark.
    /// </summary>
    [DataField]
    public float DarkSightRange = 1.5f;

    /// <summary>How long a shot that isn't suppressed lights its shooter for the mob. Zero ignores muzzle flashes.</summary>
    [DataField]
    public TimeSpan MuzzleReveal = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How many times further than its light allows the mob keeps sight of the hostile it already watches, up to its
    /// full sight range, so one at the edge of the dark isn't lost and found again with every step.
    /// </summary>
    [DataField]
    public float TrackFactor = 1.25f;

    /// <summary>
    /// The light level on a hostile, from 0 to 1 as the engine's light shader works it out, at which the mob sees it at
    /// its full range. About 3 tiles from an ordinary wall light.
    /// </summary>
    [DataField]
    public float WellLit = 0.25f;

    /// <summary>Whether a flashed or blinded mob sees nothing for as long as the effect lasts.</summary>
    [DataField]
    public bool Blindable = true;

    /// <summary>Whether the mob saw nothing at its last look because it was flashed or blinded.</summary>
    [ViewVariables]
    public bool Blinded;

    /// <summary>Sight multiplier for a hostile standing still.</summary>
    [DataField]
    public float StillFactor = 0.7f;

    /// <summary>Sight multiplier for a sprinting hostile.</summary>
    [DataField]
    public float SprintFactor = 1.3f;

    /// <summary>Sight multiplier for a hostile lying down.</summary>
    [DataField]
    public float DownFactor = 0.6f;

    /// <summary>
    /// Whether the mob can tell what its hostile holds: a gun, a melee weapon or nothing. One that cannot treats
    /// every hostile alike.
    /// </summary>
    [DataField]
    public bool ReadsWeapons;

    /// <summary>
    /// Whether a target the mob spared while it was down is fought again once it is back on its feet.
    /// </summary>
    [DataField]
    public bool ResumesOnRecovered = true;

    /// <summary>Spared targets that were seen down.</summary>
    [ViewVariables]
    public HashSet<EntityUid> SparedDown = new();

    /// <summary>How far a light is looked for around a hostile.</summary>
    [DataField]
    public float LightRange = 12f;

    /// <summary>Awareness a quiet sound adds for the one who made it.</summary>
    [DataField]
    public float HeardAwareness = 0.5f;

    /// <summary>Hearing range is multiplied by this for each wall between the mob and the sound.</summary>
    [DataField]
    public float WallHearing = 0.7f;

    /// <summary>A failed path to a hostile is forgotten after this, so the mob tries again.</summary>
    [DataField]
    public TimeSpan NoPathMemory = TimeSpan.FromSeconds(2);

    /// <summary>How close each unknown hostile is to being noticed, from 0 to 1.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, float> Awareness = new();

    /// <summary>
    /// When the mob last let a hostile go, having seen its known spot empty or found no path to one it never saw, so
    /// an ally's older report of it is not taken up again.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> SeenEmpty = new();

    /// <summary>Where the mob lost the hostile.</summary>
    [ViewVariables]
    public EntityCoordinates LostPosition = EntityCoordinates.Invalid;

    /// <summary>Which way the hostile was moving when the mob lost it, in the frame of <see cref="LostPosition"/>.</summary>
    [ViewVariables]
    public Vector2 LostHeading;

    /// <summary>When the mob lost the hostile.</summary>
    [ViewVariables]
    public TimeSpan LostAt;

    /// <summary>When the senses last let go of a hostile for any reason, lost from sight or no longer scored.</summary>
    [ViewVariables]
    public TimeSpan HostileClearedAt;

    /// <summary>Time between sense passes while the mob has a hostile or an alert.</summary>
    [DataField]
    public TimeSpan ContactSenseInterval = TimeSpan.FromSeconds(0.2);

    /// <summary>Set when the mob should replan at once. Cleared when its plan is next asked for.</summary>
    [ViewVariables]
    public bool Rethink;

    /// <summary>
    /// Set with <see cref="Rethink"/> when the running plan must end even if nothing better is found.
    /// </summary>
    [ViewVariables]
    public bool DropPlan;

    /// <summary>When a rethink was last asked for from outside a sense pass; the replan waits for a pass at or after it.</summary>
    [ViewVariables]
    public TimeSpan RethinkAt;

    /// <summary>Sense passes run, for checks spread over several passes.</summary>
    [ViewVariables]
    public int Passes;

    /// <summary>
    /// How long a change in whether its hostile is visible must last before the mob replans for it. A hostile seen for
    /// the first time, or a new hostile, replans at once.
    /// </summary>
    [DataField]
    public TimeSpan VisibilityHold = TimeSpan.FromSeconds(0.4);

    /// <summary>Whether the hostile was visible when the mob last replanned for its senses.</summary>
    [ViewVariables]
    public bool PlannedVisible;

    /// <summary>Since when the hostile's visibility has differed from <see cref="PlannedVisible"/>. Zero while it doesn't.</summary>
    [ViewVariables]
    public TimeSpan VisibilityChangedAt;

    /// <summary>Speed toward the mob at which a hostile within rush range counts as rushing.</summary>
    [DataField]
    public float RushSpeed = 2.5f;

    /// <summary>A hostile farther than this never counts as rushing.</summary>
    [DataField]
    public float RushRange = 8f;

    /// <summary>How long the mob stays rushed after the last rush.</summary>
    [DataField]
    public TimeSpan RushHold = TimeSpan.FromSeconds(3);

    /// <summary>Speed away from the mob at which its hostile beyond flight range counts as running away.</summary>
    [DataField]
    public float FledSpeed = 3.5f;

    /// <summary>A hostile nearer than this never counts as running away.</summary>
    [DataField]
    public float FledRange = 5f;

    /// <summary>How long after the hostile ran away before the mob can call it out again.</summary>
    [DataField]
    public TimeSpan FledHold = TimeSpan.FromSeconds(10);

    /// <summary>Tiles a second away from the mob at which its hostile counts as leaving. 0 turns it off.</summary>
    [DataField]
    public float LeaveSpeed = 1f;

    /// <summary>
    /// How long the hostile counts as leaving after it was last seen moving away. A mob that is not under fire does
    /// not duck into cover from a leaving hostile, so it keeps after it.
    /// </summary>
    [DataField]
    public TimeSpan LeaveHold = TimeSpan.FromSeconds(4);

    /// <summary>How long the hostile must be out of sight before the mob calls it lost.</summary>
    [DataField]
    public TimeSpan LostGap = TimeSpan.FromSeconds(3);

    /// <summary>How long the mob stays on guard after it last had a hostile. Zero turns guarding off.</summary>
    [DataField]
    public TimeSpan GuardTime;

    /// <summary>The mob stays on guard until this time.</summary>
    [ViewVariables]
    public TimeSpan GuardUntil;

    /// <summary>How long after it last sensed a hostile itself the mob keeps tracking its real position.</summary>
    [DataField]
    public TimeSpan Intuition = TimeSpan.FromSeconds(3);

    /// <summary>How long after a loud sound or an attack a lost hostile still raises a loud alert.</summary>
    [DataField]
    public TimeSpan LoudMemory = TimeSpan.FromSeconds(20);

    /// <summary>Seconds before the mob alerts allies to a new hostile, or an ally follows its glance.</summary>
    [DataField]
    public float CalloutDelayMin = 0.5f;

    /// <summary>Most seconds before the mob alerts allies to a new hostile, or an ally follows its glance.</summary>
    [DataField]
    public float CalloutDelayMax = 1f;

    /// <summary>Score bonus for a hostile the mob sees.</summary>
    [DataField]
    public float VisibleWeight = 0.5f;

    /// <summary>Score bonus for damage the hostile dealt, full at the damage scale.</summary>
    [DataField]
    public float DamageWeight = 0.5f;

    /// <summary>Damage dealt at which <see cref="DamageWeight"/> is given in full.</summary>
    [DataField]
    public float DamageScale = 30f;

    /// <summary>Damage a hostile dealt that the mob forgets per second.</summary>
    [DataField]
    public float DamageDecay = 5f;

    /// <summary>Score taken off a hostile per ally already focused on it.</summary>
    [DataField]
    public float CrowdWeight = 0.15f;

    /// <summary>Score bonus for a hostile with a gun. One with a melee weapon gets half.</summary>
    [DataField]
    public float ArmedWeight = 0.15f;

    /// <summary>Added to a hostile's score by how close it is to going down, so the mob picks the weakest.</summary>
    [DataField]
    public float HurtWeight;

    /// <summary>
    /// Added to the score of a hostile with no other known hostile within <see cref="IsolatedRange"/>, so the mob
    /// picks the one that stands alone. Only counts with more than one hostile known.
    /// </summary>
    [DataField]
    public float IsolatedWeight;

    [DataField]
    public float IsolatedRange = 4f;

    /// <summary>Score bonus for the hostile the mob already focuses on.</summary>
    [DataField]
    public float StickWeight = 0.25f;

    /// <summary>Taken off a hostile's score while an ally stands in the mob's line of fire to it.</summary>
    [DataField]
    public float BlockedWeight = 2f;

    /// <summary>Hostiles the mob knows of, best score first.</summary>
    [ViewVariables]
    public List<MobKnownHostile> Known = new();

    /// <summary>How many hostiles the mob knows of.</summary>
    [ViewVariables]
    public int Hostiles;

    /// <summary>Known hostiles with guns on the mob's map, skipping those outside a hard leash.</summary>
    [ViewVariables]
    public int Guns;

    /// <summary>When the last sense pass ran.</summary>
    [ViewVariables]
    public TimeSpan LastSense;

    /// <summary>The mob counts as rushed until this time.</summary>
    [ViewVariables]
    public TimeSpan RushedUntil;

    /// <summary>The mob does not call out its hostile running away again until this time.</summary>
    [ViewVariables]
    public TimeSpan FledUntil;

    /// <summary>The hostile counts as leaving until this time.</summary>
    [ViewVariables]
    public TimeSpan LeavingUntil;

    /// <summary>When the mob alerts allies to the hostile it just saw.</summary>
    [ViewVariables]
    public TimeSpan CalloutAt;

    /// <summary>The mob has called out that it lost its hostile, and not seen it since.</summary>
    [ViewVariables]
    public bool LostCalled;

    /// <summary>Who last attacked the mob, or for a wary mob what it watches or runs from; null for a bare position.</summary>
    [ViewVariables]
    public EntityUid? Threat;

    /// <summary>Where the threat was when it attacked, or when the wary mob last saw it.</summary>
    [ViewVariables]
    public EntityCoordinates ThreatPosition = EntityCoordinates.Invalid;

    /// <summary>The mob remembers its last attacker until this time.</summary>
    [ViewVariables]
    public TimeSpan ThreatUntil;

    /// <summary>Where the current alert points.</summary>
    [ViewVariables]
    public EntityCoordinates AlertPosition = EntityCoordinates.Invalid;

    /// <summary>When the current alert ends.</summary>
    [ViewVariables]
    public TimeSpan AlertUntil;

    /// <summary>How strong the current alert is.</summary>
    [ViewVariables]
    public MobAlertKind AlertKind;

    /// <summary>A lost hostile still raises a loud alert until this time.</summary>
    [ViewVariables]
    public TimeSpan LoudUntil;

    /// <summary>The hostile the mob last failed to find a path to.</summary>
    [ViewVariables]
    public EntityUid? NoPath;

    /// <summary>Where that hostile was when the path failed.</summary>
    [ViewVariables]
    public EntityCoordinates NoPathPosition = EntityCoordinates.Invalid;

    /// <summary>When the path failed.</summary>
    [ViewVariables]
    public TimeSpan NoPathAt;

    /// <summary>Earliest time the mob sends its next alert.</summary>
    [ViewVariables]
    public TimeSpan NextAlert;

    /// <summary>Earliest time the mob reacts to another loud sound.</summary>
    [ViewVariables]
    public TimeSpan NextHeard;

    /// <summary>When the next sense pass runs.</summary>
    [ViewVariables]
    public TimeSpan NextSense;

    /// <summary>The known hostile with the best score.</summary>
    [ViewVariables]
    public EntityUid? Hostile;

    /// <summary>Where the mob thinks <see cref="Hostile"/> is.</summary>
    [ViewVariables]
    public EntityCoordinates HostilePosition = EntityCoordinates.Invalid;

    /// <summary>Distance to <see cref="HostilePosition"/>.</summary>
    [ViewVariables]
    public float HostileDistance;

    /// <summary>The mob sees <see cref="Hostile"/> now.</summary>
    [ViewVariables]
    public bool HostileVisible;

    /// <summary>What <see cref="Hostile"/> holds.</summary>
    [ViewVariables]
    public MobThreatWeapon HostileWeapon;

    /// <summary>Where <see cref="Hostile"/> was last seen.</summary>
    [ViewVariables]
    public EntityCoordinates LastSeenPosition = EntityCoordinates.Invalid;

    /// <summary>When <see cref="Hostile"/> was last seen.</summary>
    [ViewVariables]
    public TimeSpan LastSeen;

    /// <summary>When the mob next glances around.</summary>
    [ViewVariables]
    public TimeSpan NextGlance;

    /// <summary>When the mob last glanced, so allies can look the same way.</summary>
    [ViewVariables]
    public TimeSpan GlanceAt;

    /// <summary>What the mob last glanced at.</summary>
    [ViewVariables]
    public EntityCoordinates GlancePosition = EntityCoordinates.Invalid;

    /// <summary>Allies within <see cref="AllyRange"/> on the last sense pass.</summary>
    [ViewVariables]
    public int Allies;

    /// <summary>The nearest of those allies.</summary>
    [ViewVariables]
    public EntityUid? NearestAlly;

    /// <summary>Until when the mob notices hostiles at once, after a report it wasn't sent on.</summary>
    [ViewVariables]
    public TimeSpan BracedUntil;

    /// <summary>
    /// How many sense intervals a mob beyond its <see cref="NumobComponent.FarRange"/> of every player waits between
    /// passes while it has no hostile, threat, alert or brace. One or less keeps its interval.
    /// </summary>
    [DataField]
    public float FarIntervalScale = 3f;

    /// <summary>
    /// How many contact sense intervals a mob in contact waits between passes while no player is within
    /// <see cref="UnwatchedRange"/> and neither its hostile nor its threat is played. 1 turns it off.
    /// </summary>
    [DataField]
    public float UnwatchedContactScale = 2f;

    /// <summary>The distance from every player on its map past which nobody watches the mob's fight.</summary>
    [DataField]
    public float UnwatchedRange = 32f;

    /// <summary>
    /// For a mob without <see cref="MobAimComponent"/>, such as a spitter: until when a built-in shot's line to
    /// <see cref="FireLineClearTarget"/> counts as clear of allies without a new check.
    /// </summary>
    [ViewVariables]
    public TimeSpan FireLineClearUntil;

    /// <summary>The target the built-in shot's clear line was checked against.</summary>
    [ViewVariables]
    public EntityUid? FireLineClearTarget;

    /// <summary>Whether the last sense pass found the mob far from every player and out of contact.</summary>
    [ViewVariables]
    public bool Far;

    /// <summary>
    /// How alert the mob is, worked out once each sense pass (<c>MobSensesSystem.UpdateAlertLevel</c>) from its hostile,
    /// threat, alerts, brace, guard, search, wariness and awareness. Read it rather than those states.
    /// </summary>
    [ViewVariables]
    public MobAlertLevel AlertLevel;
}

/// <summary>How alert a mob is, calmest first. Each level holds when any of its causes does and no higher one's.</summary>
public enum MobAlertLevel : byte
{
    /// <summary>Nothing troubles it.</summary>
    Calm,

    /// <summary>Braced, on guard after a fight, wary of something, or half-noticing a hostile.</summary>
    Uneasy,

    /// <summary>A quiet alert runs, or it searches for a lost hostile.</summary>
    Searching,

    /// <summary>A loud or contact alert runs, or something it watches or that hurt it is still remembered.</summary>
    Alerted,

    /// <summary>It has a hostile.</summary>
    Engaged,
}

/// <summary>What a mob knows of one hostile.</summary>
public sealed class MobKnownHostile
{
    /// <summary>The hostile.</summary>
    public EntityUid Uid;

    /// <summary>Where the mob thinks the hostile is, tracking it while seen or within intuition.</summary>
    public EntityCoordinates Position = EntityCoordinates.Invalid;

    /// <summary>Where the hostile was last seen.</summary>
    public EntityCoordinates SeenPosition = EntityCoordinates.Invalid;

    /// <summary>The hostile's velocity when last seen, in the frame of <see cref="SeenPosition"/>.</summary>
    public Vector2 Velocity;

    /// <summary>When the hostile was last seen. Zero if never.</summary>
    public TimeSpan LastSeen;

    /// <summary>When the mob itself last sensed the hostile, by seeing it or being struck by it. Zero if never.</summary>
    public TimeSpan SensedAt;

    /// <summary>When the mob first knew of the hostile.</summary>
    public TimeSpan NoticedAt;

    /// <summary>Kept track of but never picked as the mob's hostile (<see cref="MobSenseHostilesEvent.Held"/>).</summary>
    public bool Held;

    /// <summary>When <see cref="Position"/> was last updated.</summary>
    public TimeSpan PositionAt;

    /// <summary>The mob forgets the hostile after this time.</summary>
    public TimeSpan KnownUntil;

    /// <summary>Seen on the last sense pass.</summary>
    public bool Visible;

    /// <summary>Within vision range on the last sense pass.</summary>
    public bool Near;

    /// <summary>Distance to <see cref="Position"/>.</summary>
    public float Distance;

    /// <summary>What the hostile holds.</summary>
    public MobThreatWeapon Weapon;

    /// <summary>Damage the hostile dealt the mob, fading over time.</summary>
    public float Damage;

    /// <summary>Target score. The highest becomes the mob's hostile.</summary>
    public float Score;

    /// <summary>Position of the last sample for spotting a rush.</summary>
    public Vector2 RushSample;

    /// <summary>When <see cref="RushSample"/> was taken.</summary>
    public TimeSpan RushSampleAt;
}

/// <summary>Which allies hear a mob's alert.</summary>
public enum MobAlertMode : byte
{
    /// <summary>Allies within alert range.</summary>
    Callout,

    /// <summary>Allies within alert range that can see the mob.</summary>
    Witness,
}

/// <summary>How strong an alert is, weakest first.</summary>
public enum MobAlertKind : byte
{
    Quiet,
    Loud,
    Contact,
}

/// <summary>The kind of weapon a hostile holds.</summary>
public enum MobThreatWeapon : byte
{
    None,
    Melee,
    Gun,
}
