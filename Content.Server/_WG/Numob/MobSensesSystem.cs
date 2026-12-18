using Robust.Shared.Physics.Components;
using System.Numerics;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stealth;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators.Combat.Melee;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators.Combat.Ranged;
using Content.Server.NPC.Systems;
using Content.Shared.NPC;
using Content.Shared._WG.Performance;


namespace Content.Server._WG.Numob;

/// <summary>
/// Tracks the hostiles each mob knows about, picks its hostile, and passes alerts between allies. Each awake numob mob
/// senses from this system's update at its own interval; everything else, HTN preconditions included, reads the
/// cached result through <see cref="Sense"/>.
/// </summary>
public sealed partial class MobSensesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobCommsSystem _comms = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private MobDormantSystem _dormant = default!;
    [Dependency] private MobMemorySystem _memory = default!;
    [Dependency] private MobMercySystem _mercy = default!;
    [Dependency] private MobPatrolSystem _patrol = default!;
    [Dependency] private MobHazardSystem _hazard = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobWarySystem _wary = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobHostSystem _hosts = default!;

    /// <summary>The <see cref="MobAggroSystem"/> owner of aggro an ally's alert gave the mob.</summary>
    public const string AlertAggro = "numob-alert";

    private static readonly TimeSpan ShotWindow = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<Entity<MobSensesComponent>> _listeners = new();
    private readonly HashSet<Entity<NpcFactionMemberComponent>> _nearby = new();
    private readonly HashSet<Entity<MobStateComponent>> _glanced = new();
    private readonly HashSet<Entity<MobStateComponent>> _fireLine = new();
    private readonly List<EntityUid> _hostiles = new();
    private readonly HashSet<EntityUid> _held = new();
    private readonly HashSet<EntityUid> _heardShooters = new();
    private readonly Dictionary<EntityUid, int> _crowd = new();
    private readonly Dictionary<EntityUid, int> _hunters = new();
    private readonly Dictionary<MobKnownHostile, MapCoordinates> _knownAt = new();
    private readonly HashSet<EntityUid> _firstSeen = new();

    /// <summary>How long a sight ray between two entities is trusted.</summary>
    private static readonly TimeSpan SightMemory = TimeSpan.FromSeconds(0.1);
    private TimeSpan _nextSightSweep;
    private TimeSpan _nextRevealSweep;
    private const int SightSweepAt = 1024;

    /// <summary>Most sight rays one sense pass casts at its candidates, nearest first.</summary>
    private const int SightRays = 6;

    /// <summary>How many slots the first sense passes are spread over.</summary>
    private const int FirstPassSlots = 8;

    /// <summary>A stale known hostile's spot is looked at every this many passes.</summary>
    private const int StaleCheckEvery = 3;
    /// <summary>Most hostiles whose spot a mob remembers seeing empty before it clears the list.</summary>
    private const int SeenEmptyLimit = 16;

    /// <summary>Gap between the staggered sense passes of mobs asked to rethink at once.</summary>
    private static readonly TimeSpan RethinkSpread = TimeSpan.FromMilliseconds(25);
    private const int RethinkSlots = 4;

    private readonly Dictionary<(EntityUid Viewer, EntityUid Target), (bool Seen, TimeSpan Until)> _sight = new();
    private readonly Dictionary<EntityUid, TimeSpan> _revealed = new();

    /// <summary>What the running pass saw of each candidate, worked out before they are judged.</summary>
    private readonly Dictionary<EntityUid, PassSight> _passSight = new();
    private readonly List<(EntityUid Uid, float Order)> _sightOrder = new();

    private readonly Dictionary<EntityUid, bool> _allies = new();
    private EntityUid _alliesOf;
    private GameTick _alliesTick;

    /// <summary>The mob whose sense pass is running, if any.</summary>
    private EntityUid _sensing;

    /// <summary>What advance paths planned since the last update found, applied by the update.</summary>
    private readonly List<(EntityUid Mob, EntityUid? Hostile, EntityCoordinates Target, bool Visible, bool Found)> _advancePaths = new();
    private const string TargetKey = NumobBlackboard.Target;
    private const float MovingSpeed = 0.5f;
    private TimeSpan _hearingSample = TimeSpan.MinValue;
    private float _hearingRange;
    private const int LeadSteps = 2;
    private const float MaxAllySpeed = 6f;
    private const int SampleGap = 3;
    private const float FirstStep = 0.5f;
    private TimeSpan _heardShootersUntil;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobSensesComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<MobSensesComponent, MobStandDownEvent>(OnStandDown);
        SubscribeLocalEvent<FlyBySoundComponent, StartCollideEvent>(OnFlyBy);
        SubscribeLocalEvent<GunComponent, GunShotEvent>(OnGunShot);
        InitializePerception();
        // Senses are fresh when the NPCs plan, which happens in NPCSystem's update.
        UpdatesBefore.Add(typeof(NPCSystem));
    }

    /// <summary>Applies what planned advances found, then senses every awake numob mob whose interval is due.</summary>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
        {
            _advancePaths.Clear();
            return;
        }

        CheckContacts();
        ApplyAdvancePaths();
        var now = _timing.CurTime;
        // Starts from the awake NPCs: the dead and the sleeping keep their senses but take no pass.
        var query = EntityQueryEnumerator<ActiveNPCComponent, MobSensesComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out _, out var senses, out var ai))
        {
            // Mobs spawned together would all sense on the same tick, so their first passes are spread over one interval.
            if (senses.NextSense == TimeSpan.Zero)
                senses.NextSense = now + senses.SenseInterval * (uid.Id % FirstPassSlots / (float) FirstPassSlots);

            if (ai.Live && now >= senses.NextSense)
                Refresh(uid, senses);
        }
    }

    /// <summary>
    /// Notes what an advance path planned to the mob's hostile found. Planning changes nothing: the next update logs
    /// a failure and forgets an unseen hostile it only heard or was told of, or remembers the spot of any other so
    /// the mob doesn't retry it.
    /// </summary>
    public void ReportAdvancePath(EntityUid mob, EntityUid? hostile, EntityCoordinates target, bool visible, bool found)
    {
        _advancePaths.Add((mob, hostile, target, visible, found));
    }

    private void ApplyAdvancePaths()
    {
        if (_advancePaths.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var (mob, hostile, target, visible, found) in _advancePaths)
        {
            if (!TryComp<MobSensesComponent>(mob, out var senses))
                continue;

            if (found)
            {
                senses.NoPath = null;
                continue;
            }

            _ai.Log(mob, MobDecisionKind.NoPath, _ai.ToMap(target));
            // No way round what it was stuck at, so the detour ends and a mob that breaks obstacles may break it.
            if (now < senses.DetourUntil)
                senses.DetourUntil = TimeSpan.Zero;

            // One the mob sensed itself, seen or struck by, is kept and tried again after the no-path memory.
            if (!visible && hostile is { } unseen && Find(senses.Known, unseen) is not { SensedAt.Ticks: > 0 })
            {
                LetGo(senses, unseen, now);
                Forget(mob, unseen);
                continue;
            }

            MarkNoPath(senses, hostile, target);
        }

        _advancePaths.Clear();
    }

    /// <summary>Marks the hostile unreachable from now, at the given spot, so the mob doesn't retry it for a while.</summary>
    public void MarkNoPath(MobSensesComponent senses, EntityUid? hostile, EntityCoordinates at)
    {
        senses.NoPath = hostile;
        senses.NoPathPosition = at;
        senses.NoPathAt = _timing.CurTime;
    }

    /// <summary>Marks the hostile let go now, so an ally's report no newer than this is not taken up again.</summary>
    private void LetGo(MobSensesComponent senses, EntityUid hostile, TimeSpan now)
    {
        if (senses.SeenEmpty.Count >= SeenEmptyLimit)
            senses.SeenEmpty.Clear();
        senses.SeenEmpty[hostile] = now;
    }

    /// <summary>Whether the mob's last sense pass saw the hostile.</summary>
    public bool Sees(EntityUid uid, EntityUid hostile)
    {
        return TryComp<MobSensesComponent>(uid, out var senses) && Find(senses.Known, hostile) is { Visible: true };
    }

    /// <summary>What the mob knows of the hostile, or null when it doesn't know it.</summary>
    public MobKnownHostile? GetKnown(EntityUid uid, EntityUid hostile)
    {
        return TryComp<MobSensesComponent>(uid, out var senses) ? Find(senses.Known, hostile) : null;
    }

    /// <summary>
    /// Whether the viewer has a line of sight to the target within the range: the one sight test every numob mob,
    /// crew included, sees by. Only occluders block it, not a crate, a body or a crewmate in between.
    /// </summary>
    public bool CanSeeEntity(EntityUid viewer, EntityUid target, float range)
    {
        if (TerminatingOrDeleted(target))
            return false;

        var from = _transform.GetMapCoordinates(viewer);
        var to = _transform.GetMapCoordinates(target);
        return from.MapId == to.MapId
            && (to.Position - from.Position).LengthSquared() <= range * range
            && SightRay(viewer, target, from, to, _timing.CurTime);
    }

    /// <summary>
    /// Whether nothing occludes the line from the viewer to the target, cached per pair for 0.1 seconds. A sense pass
    /// casts <paramref name="fresh"/> and refreshes the cache for the other readers.
    /// </summary>
    private bool SightRay(EntityUid viewer, EntityUid target, MapCoordinates from, MapCoordinates to, TimeSpan now,
        bool fresh = false)
    {
        var key = (viewer, target);
        if (!fresh && _sight.TryGetValue(key, out var cached) && now < cached.Until)
            return cached.Seen;

        if (_sight.Count >= SightSweepAt && now >= _nextSightSweep)
        {
            _nextSightSweep = now + SightMemory;
            SweepSight(now);
        }

        var seen = CanSee(from, to);
        _sight[key] = (seen, now + SightMemory);
        return seen;
    }

    private void SweepSight(TimeSpan now)
    {
        foreach (var (key, cached) in _sight)
        {
            if (now >= cached.Until)
                _sight.Remove(key);
        }
    }

    /// <summary>
    /// Makes every mob see the target through its stealth until the time, as after it attacked. A later time
    /// extends an earlier one.
    /// </summary>
    public void Reveal(EntityUid target, TimeSpan until)
    {
        if (_revealed.TryGetValue(target, out var old) && old >= until)
            return;

        if (_revealed.Count >= SweepAt && _timing.CurTime >= _nextRevealSweep)
        {
            _nextRevealSweep = _timing.CurTime + SightMemory;
            SweepReveals(_timing.CurTime);
        }

        _revealed[target] = until;
    }

    /// <summary>Whether <see cref="Reveal"/> still shows the target.</summary>
    private bool IsRevealed(EntityUid target)
    {
        if (!_revealed.TryGetValue(target, out var until))
            return false;

        if (_timing.CurTime < until)
            return true;

        _revealed.Remove(target);
        return false;
    }

    private void SweepReveals(TimeSpan now)
    {
        foreach (var (target, until) in _revealed)
        {
            if (now >= until)
                _revealed.Remove(target);
        }
    }

    /// <summary>
    /// Asks for a fresh sense pass and a replan on it. The pass is brought forward by a small per-mob offset, so mobs
    /// asked at once, as by one gunshot, sense and replan over a few ticks rather than all in one. A numob mob without
    /// senses replans at once.
    /// </summary>
    public void Rethink(EntityUid uid)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
            Rethink(uid, senses);
        else if (TryComp<NumobComponent>(uid, out var ai))
            ai.Rethink = true;
    }

    private void Rethink(EntityUid uid, MobSensesComponent senses)
    {
        senses.Rethink = true;
        // Asked from the mob's own pass, the replan takes the senses that pass just made.
        if (uid == _sensing)
            return;

        var now = _timing.CurTime;
        senses.RethinkAt = now;
        var at = now + RethinkSpread * (uid.Id % RethinkSlots);
        if (at < senses.NextSense)
            senses.NextSense = at;
    }

    /// <summary>Whether the mob counts the other as an ally, memoised for the mob for the rest of the tick.</summary>
    private bool IsAllyCached(EntityUid uid, EntityUid other)
    {
        var tick = _timing.CurTick;
        if (uid != _alliesOf || tick != _alliesTick)
        {
            _allies.ClearAndTrim();
            _alliesOf = uid;
            _alliesTick = tick;
        }

        if (!_allies.TryGetValue(other, out var ally))
        {
            ally = _ai.IsAlly(uid, other);
            _allies[other] = ally;
        }

        return ally;
    }

    /// <summary>Makes the mob notice hostiles at once and look often until the time runs out.</summary>
    public void Brace(MobSensesComponent senses, TimeSpan until)
    {
        if (until > senses.BracedUntil)
            senses.BracedUntil = until;
    }

    /// <summary>Whether the entity is alive, conscious and hasn't surrendered, so a mob still fights it.</summary>
    public bool IsFighting(EntityUid uid, bool spare = true)
    {
        if (!HasComp<MobStateComponent>(uid))
        {
            var live = new MobLiveTargetEvent();
            RaiseLocalEvent(uid, ref live);
            return live.Live;
        }

        return _mobState.IsAlive(uid)
            && !(TryComp<WolfmedConsciousnessComponent>(uid, out var consciousness)
                && consciousness.State != WolfmedConsciousness.Up)
            && !(spare && TryComp<MobMoraleComponent>(uid, out var morale) && morale.State == MobMoraleState.Surrender);
    }

    /// <summary>Whether the mob leaves a hostile that has surrendered alone.</summary>
    public bool SparesSurrendered(EntityUid uid)
    {
        return !TryComp<MobSensesComponent>(uid, out var senses) || senses.SparesSurrendered;
    }

    /// <summary>The mob's senses as its last sense pass left them. Reading them changes nothing.</summary>
    public MobSensesComponent? Sense(EntityUid uid)
    {
        return CompOrNull<MobSensesComponent>(uid);
    }

    /// <summary>
    /// Whether the mob senses a hostile or a recent threat (unless <paramref name="sensedOnly"/>), or lost or let go of
    /// one within <paramref name="lostWithin"/>. A mob without senses counts as in contact.
    /// </summary>
    public bool InContact(EntityUid uid, TimeSpan lostWithin = default, bool sensedOnly = false)
    {
        if (Sense(uid) is not { } senses)
            return true;

        var now = _timing.CurTime;
        if (senses.Hostile != null || !sensedOnly && now < senses.ThreatUntil)
            return true;

        var last = senses.LostAt > senses.HostileClearedAt ? senses.LostAt : senses.HostileClearedAt;
        return lostWithin > TimeSpan.Zero && last > TimeSpan.Zero && now - last < lostWithin;
    }

    /// <summary>Whether the mob has a hostile, a threat, an alert or a brace running: never slowed for distance.</summary>
    public static bool InContact(MobSensesComponent senses, TimeSpan now)
    {
        return senses.Hostile != null
            || now < senses.AlertUntil
            || now < senses.BracedUntil
            || now < senses.ThreatUntil;
    }

    /// <summary>Marks the senses as planned on, for the visibility hold: called when a replan takes them in.</summary>
    public static void MarkPlanned(MobSensesComponent senses)
    {
        senses.Rethink = false;
        senses.PlannedVisible = senses.HostileVisible;
        senses.VisibilityChangedAt = TimeSpan.Zero;
    }

    /// <summary>
    /// Whether the mob's plan fights the senses' hostile, so they may retarget its <see cref="NumobBlackboard.Target"/>:
    /// it is swinging or firing, or it took its target from them (<see cref="MobPickTargetOperator"/>). An errand's
    /// target, such as a puddle, is never touched.
    /// </summary>
    private static bool RetargetsFight(HTNComponent htn)
    {
        if (htn.Plan is not { } plan)
            return false;

        return plan.Owns(MobPlanPurpose.CombatTarget);
    }

    private void ClearHostile(EntityUid uid, MobSensesComponent senses, float vision, string why)
    {
        if (senses.Hostile is { } previous)
        {
            if (_ai.Tracing)
                _ai.TraceNote(uid, "hostile",
                    $"cleared {(TerminatingOrDeleted(previous) ? "deleted" : GetNetEntity(previous).Id.ToString())} {why}");
            senses.HostileClearedAt = _timing.CurTime;

            if (TryComp<HTNComponent>(uid, out var htn))
            {
                htn.Blackboard.Remove<EntityUid>(NumobBlackboard.Hostile);

                // A lower-priority idle plan cannot interrupt an attack. Invalidate its target instead.
                if (RetargetsFight(htn)
                    && htn.Blackboard.TryGetValue<EntityUid>(TargetKey, out var target, EntityManager) && target == previous)
                {
                    htn.Blackboard.Remove<EntityUid>(TargetKey);
                    if (_ai.Tracing)
                        _ai.TraceNote(uid, "target", $"dropped {(TerminatingOrDeleted(previous) ? "deleted" : GetNetEntity(previous).Id.ToString())} {why}");
                }
            }

            Rethink(uid, senses);
        }

        senses.Hostile = null;
        senses.HostileVisible = false;
        senses.HostileDistance = vision;
        senses.HostileWeapon = MobThreatWeapon.None;
    }

    /// <summary>A mob that died drops its fight: what it knew, its threat, alerts and target. It keeps its senses' tuning.</summary>
    private void OnStandDown(Entity<MobSensesComponent> ent, ref MobStandDownEvent args)
    {
        var senses = ent.Comp;
        ClearHostile(ent, senses, Vision(ent), "stand down");
        senses.Known.Clear();
        senses.Awareness.Clear();
        senses.SeenEmpty.Clear();
        senses.Hostiles = 0;
        senses.Guns = 0;
        senses.ThreatUntil = TimeSpan.Zero;
        senses.AlertUntil = TimeSpan.Zero;
        senses.BracedUntil = TimeSpan.Zero;
        senses.GuardUntil = TimeSpan.Zero;
        senses.RushedUntil = TimeSpan.Zero;
        senses.LoudUntil = TimeSpan.Zero;
        senses.NoPath = null;
        senses.AlertLevel = MobAlertLevel.Calm;
        senses.Rethink = true;
        if (TryComp<HTNComponent>(ent, out var htn))
            htn.Blackboard.Remove<EntityUid>(TargetKey);
    }

    private static MobKnownHostile? Find(List<MobKnownHostile> known, EntityUid uid)
    {
        foreach (var entry in known)
        {
            if (entry.Uid == uid)
                return entry;
        }

        return null;
    }
}

/// <summary>
/// Raised on a mob once a sense pass has worked out which known hostiles it sees, before unseen ones are dropped, so
/// another module can share those sightings or place hostiles others saw.
/// </summary>
[ByRefEvent]
public readonly record struct MobSensedHostilesEvent(List<MobKnownHostile> Known, TimeSpan Now);

/// <summary>What one sense pass saw of a candidate hostile. Unchecked past the pass's ray budget.</summary>
internal readonly record struct PassSight(MapCoordinates Position, float Distance, bool Visible, bool Checked);
