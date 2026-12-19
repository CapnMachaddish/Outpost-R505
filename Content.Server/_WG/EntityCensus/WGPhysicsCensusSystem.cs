using System.Linq;
using System.Numerics;
using Content.Server.Physics.Controllers;
using Content.Shared._Crescent.ShipShields;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Prometheus;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.EntityCensus;

/// <summary>Server cvars for <see cref="WGPhysicsCensusSystem"/>.</summary>
[CVarDefs]
public sealed class WGPhysicsCensusCVars
{
    /// <summary>Seconds between counts of the awake bodies; 0 takes none.</summary>
    public static readonly CVarDef<float> Interval =
        CVarDef.Create("wg.census.physics_interval", 30f, CVar.SERVERONLY);

    /// <summary>Every this many counts, one is written to the log; 0 logs none.</summary>
    public static readonly CVarDef<int> LogEvery =
        CVarDef.Create("wg.census.physics_log_every", 10, CVar.SERVERONLY);

    /// <summary>A body with no player this close, in metres, counts as far.</summary>
    public static readonly CVarDef<float> FarRange =
        CVarDef.Create("wg.census.physics_far_range", 96f, CVar.SERVERONLY);
}

/// <summary>What an awake body is, for the physics census. A body counts in every bucket it fits.</summary>
public enum WGAwakeBucket : byte
{
    Total,
    /// <summary>Faster than the sleep tolerance, so the solver moves it.</summary>
    Moving,
    /// <summary>Inside the sleep tolerance, waiting out its time to sleep.</summary>
    Resting,
    /// <summary>Moving, but slower than 0.5 m/s, so not far over the 0.1 m/s sleep tolerance.</summary>
    Jitter,
    /// <summary>Moving at 10 m/s or more.</summary>
    Fast,
    NoSleep,
    /// <summary>Has a touching contact, so it is solved in a contact island.</summary>
    Touching,
    Jointed,
    Grid,
    Mob,
    Projectile,
    Shield,
    /// <summary>A grid with at least one pilot answering for it.</summary>
    Piloted,
    /// <summary>A piloted grid inside the sleep tolerance.</summary>
    PilotedIdle,
    /// <summary>On a map but on no grid.</summary>
    OffGrid,
    /// <summary>On a map whose own grid is the ground, such as a planet.</summary>
    MapGrid,
    NoMap,
    Paused,
    /// <summary>On a map with no player within <c>wg.census.physics_far_range</c> of its bounds.</summary>
    Far,
    /// <summary>Far and moving: solver work no player is near enough to see.</summary>
    MovingFar,
    /// <summary>Far and a piloted hull, such as an NPC ship under steering.</summary>
    PilotedFar,
    Count,
}

/// <summary>One count of the awake bodies.</summary>
public sealed class WGPhysicsCensus
{
    public TimeSpan Taken;
    public readonly int[] Buckets = new int[(int) WGAwakeBucket.Count];
    public readonly Dictionary<string, int> Awake = new();
    public readonly Dictionary<string, int> Moving = new();
}

/// <summary>
/// Counts the bodies the physics step solves: how many move, rest, jitter, touch, never sleep, and what they are.
/// Sizes which physics work is worth cutting. The answer goes to <c>wg_physics_awake{bucket}</c>, a log line every
/// few counts and <c>wg_physcensus</c>.
/// </summary>
public sealed partial class WGPhysicsCensusSystem : EntitySystem
{
    /// <summary>Moving slower than this is jitter, in m/s.</summary>
    private const float JitterSpeed = 0.5f;

    /// <summary>Moving at least this fast is fast, in m/s.</summary>
    private const float FastSpeed = 10f;

    private const int LogRows = 10;
    private const string NoPrototype = "(none)";

    private static readonly Gauge AwakeGauge = Metrics.CreateGauge(
        "wg_physics_awake",
        "Awake physics bodies at the last physics census, by bucket; a body counts in every bucket it fits",
        new GaugeConfiguration { LabelNames = new[] { "bucket" } });

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    /// <summary>Where each map's players stand, refilled at every count.</summary>
    private readonly Dictionary<MapId, List<Vector2>> _players = new();

    private EntityQuery<FixturesComponent> _fixturesQuery;
    private EntityQuery<JointComponent> _jointQuery;
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<ProjectileComponent> _projectileQuery;
    private EntityQuery<ShipShieldComponent> _shieldQuery;
    private EntityQuery<PilotedShuttleComponent> _pilotedQuery;

    private float _interval;
    private int _logEvery;
    private float _linTolSqr;
    private float _angTolSqr;
    private float _farRangeSqr;
    private TimeSpan _next;
    private int _counted;

    /// <summary>The last count, or null before the first.</summary>
    public WGPhysicsCensus? Last { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        _fixturesQuery = GetEntityQuery<FixturesComponent>();
        _jointQuery = GetEntityQuery<JointComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _projectileQuery = GetEntityQuery<ProjectileComponent>();
        _shieldQuery = GetEntityQuery<ShipShieldComponent>();
        _pilotedQuery = GetEntityQuery<PilotedShuttleComponent>();

        Subs.CVar(_cfg, WGPhysicsCensusCVars.Interval, value => _interval = value, true);
        Subs.CVar(_cfg, WGPhysicsCensusCVars.LogEvery, value => _logEvery = value, true);
        Subs.CVar(_cfg, WGPhysicsCensusCVars.FarRange, value => _farRangeSqr = value * value, true);
        // The solver holds squared speeds against these cvars unsquared, so 0.01 means 0.1 m/s.
        Subs.CVar(_cfg, CVars.LinearSleepTolerance, value => _linTolSqr = value, true);
        Subs.CVar(_cfg, CVars.AngularSleepTolerance, value => _angTolSqr = value, true);
    }

    public override void Update(float frameTime)
    {
        if (_interval <= 0f || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + TimeSpan.FromSeconds(_interval);
        var census = TakeNow();

        _counted++;
        if (_logEvery > 0 && _counted % _logEvery == 0)
            Log.Info(Describe(census));
    }

    /// <summary>Counts every awake body now, in one pass, and publishes the result.</summary>
    public WGPhysicsCensus TakeNow()
    {
        var census = new WGPhysicsCensus { Taken = _timing.CurTime };
        var buckets = census.Buckets;
        FindPlayers();

        foreach (var (uid, body, xform) in _physics.AwakeBodies)
        {
            // An entity whose spawn threw can be left in the awake set without its metadata.
            if (!TryComp(uid, out MetaDataComponent? meta))
                continue;

            buckets[(int) WGAwakeBucket.Total]++;
            var prototype = meta.EntityPrototype?.ID ?? NoPrototype;
            census.Awake[prototype] = census.Awake.GetValueOrDefault(prototype) + 1;

            var speedSqr = body.LinearVelocity.LengthSquared();
            var moving = speedSqr > _linTolSqr || body.AngularVelocity * body.AngularVelocity > _angTolSqr;
            if (moving)
            {
                buckets[(int) WGAwakeBucket.Moving]++;
                census.Moving[prototype] = census.Moving.GetValueOrDefault(prototype) + 1;
                if (speedSqr < JitterSpeed * JitterSpeed)
                    buckets[(int) WGAwakeBucket.Jitter]++;
                else if (speedSqr >= FastSpeed * FastSpeed)
                    buckets[(int) WGAwakeBucket.Fast]++;
            }
            else
            {
                buckets[(int) WGAwakeBucket.Resting]++;
            }

            if (!body.SleepingAllowed)
                buckets[(int) WGAwakeBucket.NoSleep]++;

            if (_fixturesQuery.TryComp(uid, out var fixtures) && _physics.GetTouchingContacts((uid, fixtures)) > 0)
                buckets[(int) WGAwakeBucket.Touching]++;

            if (_jointQuery.TryComp(uid, out var joints) && joints.JointCount > 0)
                buckets[(int) WGAwakeBucket.Jointed]++;

            if (_gridQuery.HasComp(uid))
                buckets[(int) WGAwakeBucket.Grid]++;

            if (_mobQuery.HasComp(uid))
                buckets[(int) WGAwakeBucket.Mob]++;

            if (_projectileQuery.HasComp(uid))
                buckets[(int) WGAwakeBucket.Projectile]++;

            if (_shieldQuery.HasComp(uid))
                buckets[(int) WGAwakeBucket.Shield]++;

            var isPiloted = _pilotedQuery.TryComp(uid, out var piloted) && piloted.ActiveSources > 0;
            if (isPiloted)
            {
                buckets[(int) WGAwakeBucket.Piloted]++;
                if (!moving)
                    buckets[(int) WGAwakeBucket.PilotedIdle]++;
            }

            if (xform.MapUid != null && IsFar(uid, xform))
            {
                buckets[(int) WGAwakeBucket.Far]++;
                if (moving)
                    buckets[(int) WGAwakeBucket.MovingFar]++;
                if (isPiloted)
                    buckets[(int) WGAwakeBucket.PilotedFar]++;
            }

            if (xform.MapUid == null)
                buckets[(int) WGAwakeBucket.NoMap]++;
            else if (xform.GridUid == null)
                buckets[(int) WGAwakeBucket.OffGrid]++;
            else if (xform.GridUid == xform.MapUid)
                buckets[(int) WGAwakeBucket.MapGrid]++;

            if (MetaData(uid).EntityPaused)
                buckets[(int) WGAwakeBucket.Paused]++;
        }

        for (var i = 0; i < (int) WGAwakeBucket.Count; i++)
        {
            AwakeGauge.WithLabels(((WGAwakeBucket) i).ToString()).Set(buckets[i]);
        }

        Last = census;
        return census;
    }

    /// <summary>Notes where every player's entity is, by map, paused ones included.</summary>
    private void FindPlayers()
    {
        foreach (var list in _players.Values)
        {
            list.Clear();
        }

        var actors = AllEntityQuery<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == MapId.Nullspace)
                continue;

            if (!_players.TryGetValue(xform.MapID, out var list))
                _players[xform.MapID] = list = new List<Vector2>();

            list.Add(_transform.GetWorldPosition(xform));
        }
    }

    /// <summary>True if no player on the body's map is within the far range of its bounds.</summary>
    private bool IsFar(EntityUid uid, TransformComponent xform)
    {
        if (!_players.TryGetValue(xform.MapID, out var players) || players.Count == 0)
            return true;

        var bounds = _lookup.GetWorldAABB(uid, xform);
        foreach (var player in players)
        {
            var dx = MathF.Max(0f, MathF.Max(bounds.Left - player.X, player.X - bounds.Right));
            var dy = MathF.Max(0f, MathF.Max(bounds.Bottom - player.Y, player.Y - bounds.Top));
            if (dx * dx + dy * dy <= _farRangeSqr)
                return false;
        }

        return true;
    }

    /// <summary>One line for the log: the buckets and the prototypes that move most.</summary>
    public static string Describe(WGPhysicsCensus census)
    {
        var buckets = string.Join(", ",
            Enumerable.Range(0, (int) WGAwakeBucket.Count).Select(i => $"{(WGAwakeBucket) i} {census.Buckets[i]}"));
        var moving = string.Join(", ",
            census.Moving.OrderByDescending(pair => pair.Value).Take(LogRows).Select(pair => $"{pair.Key} {pair.Value}"));
        return $"Awake census: {buckets}. Moving most: {moving}";
    }
}
