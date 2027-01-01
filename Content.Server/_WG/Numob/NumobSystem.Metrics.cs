using Content.Server.NPC.HTN;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Prometheus;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    private static readonly Counter StatCounter = Metrics.CreateCounter(
        "wg_numob_events_total",
        "Numob work done, by kind: plans, point picks, path requests, rays and shots",
        new CounterConfiguration { LabelNames = ["kind"] });

    private static readonly Gauge AwakeGauge = Metrics.CreateGauge(
        "wg_numob_awake",
        "Numob mobs that are awake and planning");

    private static readonly string[] StatNames =
    [
        "plans_requested", "plans_kept", "plans_dropped", "point_picks", "cover_picks", "paths", "rays", "shots",
        "hidden_shots", "pressure_shots", "hits",
    ];

    private static readonly TimeSpan StatFlush = TimeSpan.FromSeconds(1);

    private readonly long[] _stats = new long[(int) NumobStat.Count];
    private readonly long[] _statsUnsent = new long[(int) NumobStat.Count];
    private readonly Dictionary<string, float[]> _melee = new();
    private TimeSpan _statsSince;
    private TimeSpan _nextStatFlush;

    /// <summary>Mobs that were awake at the last update.</summary>
    public int Awake { get; private set; }

    /// <summary>Seconds since the counters were last reset.</summary>
    public double StatSeconds => (_timing.CurTime - _statsSince).TotalSeconds;

    private void InitializeStats()
    {
        // On the bullet's physics, since another system already takes this event on ProjectileComponent.
        SubscribeLocalEvent<PhysicsComponent, ProjectileHitEvent>(OnProjectileHit);
    }

    private void OnProjectileHit(Entity<PhysicsComponent> ent, ref ProjectileHitEvent args)
    {
        if (args.Shooter is not { } shooter
            || !HasComp<NumobComponent>(shooter)
            || !HasComp<MobStateComponent>(args.Target))
            return;

        Tally(NumobStat.Hits);
        var hit = new MobShotHitEvent(shooter, args.Target);
        RaiseLocalEvent(ref hit);
    }

    /// <summary>Adds to one of the numob work counters.</summary>
    public void Tally(NumobStat stat, int amount = 1)
    {
        _stats[(int) stat] += amount;
        _statsUnsent[(int) stat] += amount;
    }

    /// <summary>The count of one kind of work since the last reset.</summary>
    public long GetStat(NumobStat stat)
    {
        return _stats[(int) stat];
    }

    /// <summary>What happened in melee since the last reset, by the family of the mob it happened to.</summary>
    public IReadOnlyDictionary<string, float[]> MeleeStats => _melee;

    /// <summary>Adds to one of a family's melee counters. A mob with no family counts under its prototype.</summary>
    public void TallyMelee(EntityUid uid, MobMeleeStat stat, float amount = 1f)
    {
        if (!TryComp<NumobComponent>(uid, out var ai))
            return;

        var family = ai.ActiveFamily?.Id ?? ai.Family?.Id ?? Prototype(uid)?.ID ?? string.Empty;
        if (!_melee.TryGetValue(family, out var counts))
            _melee[family] = counts = new float[(int) MobMeleeStat.Count];

        counts[(int) stat] += amount;
    }

    /// <summary>Zeroes the counters that <c>numob stats</c> prints. The Prometheus totals keep counting.</summary>
    public void ResetStats()
    {
        _melee.Clear();
        Array.Clear(_stats);
        _statsSince = _timing.CurTime;
    }

    /// <summary>Counts how an awake mob's finished planning job ended and whether a new one started.</summary>
    private void TallyPlans(NumobComponent ai, HTNComponent htn)
    {
        var job = htn.PlanningJob;
        if (job == ai.SeenJob)
            return;

        // A finished job's plan either replaced the one that ran when it was asked for, or was thrown away.
        if (ai.SeenJob != null)
            Tally(htn.Plan != null && htn.Plan != ai.SeenPlan ? NumobStat.PlansKept : NumobStat.PlansDropped);

        ai.SeenJob = job;
        ai.SeenPlan = htn.Plan;
        if (job != null)
            Tally(NumobStat.PlansRequested);
    }

    /// <summary>Stores the awake count, then sends the totals on.</summary>
    private void FlushStats(TimeSpan now, int awake)
    {
        Awake = awake;
        if (now < _nextStatFlush)
            return;

        _nextStatFlush = now + StatFlush;
        AwakeGauge.Set(awake);
        for (var i = 0; i < _statsUnsent.Length; i++)
        {
            if (_statsUnsent[i] == 0)
                continue;

            StatCounter.WithLabels(StatNames[i]).Inc(_statsUnsent[i]);
            _statsUnsent[i] = 0;
        }
    }
}

/// <summary>The kinds of numob work that are counted.</summary>
public enum NumobStat : byte
{
    /// <summary>Planning jobs started.</summary>
    PlansRequested,

    /// <summary>Planning jobs whose plan replaced the running one or filled an empty slot.</summary>
    PlansKept,

    /// <summary>Planning jobs whose result was thrown away because the running plan was as good.</summary>
    PlansDropped,

    /// <summary>Runs of the tactical point picker.</summary>
    PointPicks,

    /// <summary>Runs of the cover picker.</summary>
    CoverPicks,

    /// <summary>Path requests from the two pickers.</summary>
    Paths,

    /// <summary>Rays cast for sight, walls and the fire line.</summary>
    Rays,

    /// <summary>Shots fired by numob mobs.</summary>
    Shots,

    /// <summary>Suppressing shots at a place where the hostile was last seen.</summary>
    HiddenShots,

    /// <summary>Suppressing shots scattered around a visible hostile.</summary>
    PressureShots,

    /// <summary>Bullets from numob mobs that struck a mob.</summary>
    Hits,

    Count,
}

/// <summary>What is counted per family about melee.</summary>
public enum MobMeleeStat : byte
{
    /// <summary>Heavy windups begun.</summary>
    HeavyStarted,

    /// <summary>Heavy attacks released that damaged their target.</summary>
    HeavyHurt,

    /// <summary>Heavy attacks released with the target in the arc that did no damage to it.</summary>
    HeavyStopped,

    /// <summary>Heavy attacks released with the target not in the arc.</summary>
    HeavyWhiffed,

    /// <summary>Windups the mob gave up: an ally in the arc, or the target out of reach.</summary>
    HeavyDropped,

    /// <summary>Windups stopped before their end, by a blow or a stagger.</summary>
    HeavyBroken,

    /// <summary>Windups that ran out with no blow released.</summary>
    HeavyLapsed,

    HeavyFeinted,
    Guards,
    Parries,
    StepBacks,
    Dodges,
    Clashes,
    Punishes,
    Rests,

    /// <summary>Pull backs of a lunging mob after its attack.</summary>
    Darts,

    /// <summary>Pull backs of a lunging mob from a heavy attack.</summary>
    Flinches,

    /// <summary>Damage dealt at melee range with no gun in hand.</summary>
    DamageDealt,

    /// <summary>Damage taken from such an attacker.</summary>
    DamageTaken,

    /// <summary>Times a mob began to retreat, regroup or flee.</summary>
    PullBacks,

    /// <summary>Times a mob stayed to fight because it could not get away.</summary>
    PullStays,

    /// <summary>Times a mob that had pulled back came back.</summary>
    PullReturns,

    /// <summary>Hits taken while pulling back.</summary>
    PullHits,

    Count,
}
