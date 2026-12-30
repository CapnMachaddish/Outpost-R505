using System.Numerics;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Misc;
using Prometheus;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for <see cref="WGFarItemSleepSystem"/>.</summary>
[CVarDefs]
public sealed class WGFarItemSleepCVars
{
    /// <summary>How far from every player, in metres, an item drifting in space is stopped; 0 lets them all drift.</summary>
    public static readonly CVarDef<float> Range =
        CVarDef.Create("wg.physics.far_item_sleep_range", 96f, CVar.SERVERONLY);
}

/// <summary>
/// Stops items drifting in space where no player is near. A ship fight leaves hundreds of sheets, cables and rods behind,
/// and off a grid each takes well over a minute to slow down enough to sleep, solved every tick until then.
/// </summary>
public sealed partial class WGFarItemSleepSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private static readonly Counter SleptCounter = Metrics.CreateCounter(
        "wg_physics_far_items_slept_total",
        "Items drifting in space far from every player that were put to sleep");

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private EntityQuery<ItemComponent> _itemQuery;
    private EntityQuery<JointComponent> _jointQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<ProjectileComponent> _projectileQuery;
    private EntityQuery<TetheredComponent> _tetheredQuery;
    private EntityQuery<ThrownItemComponent> _thrownQuery;
    private EntityQuery<CEZMapComponent> _zMapQuery;
    private EntityQuery<CEZTransitMapComponent> _transitQuery;

    /// <summary>Where each map's players are, refilled at every check.</summary>
    private readonly Dictionary<MapId, List<Vector2>> _players = new();
    private readonly List<Entity<PhysicsComponent>> _far = new();
    private float _range;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _itemQuery = GetEntityQuery<ItemComponent>();
        _jointQuery = GetEntityQuery<JointComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _projectileQuery = GetEntityQuery<ProjectileComponent>();
        _tetheredQuery = GetEntityQuery<TetheredComponent>();
        _thrownQuery = GetEntityQuery<ThrownItemComponent>();
        _zMapQuery = GetEntityQuery<CEZMapComponent>();
        _transitQuery = GetEntityQuery<CEZTransitMapComponent>();
        Subs.CVar(_cfg, WGFarItemSleepCVars.Range, value => _range = value, true);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        SleepFar();
    }

    /// <summary>Puts every item drifting far from all players to sleep now; returns how many.</summary>
    public int SleepFar()
    {
        if (!(_range > 0f) || !_cfg.GetCVar(CVars.SleepAllowed))
            return 0;

        FindPlayers();
        _far.Clear();
        foreach (var (uid, body, xform) in _physics.AwakeBodies)
        {
            if (Drifts(uid, body, xform) && IsFar(uid, xform))
                _far.Add((uid, body));
        }

        // Sleeping a body takes it off the awake set, so not while walking it. It wakes when something hits it.
        foreach (var ent in _far)
        {
            if (!TerminatingOrDeleted(ent))
                _physics.SetAwake(ent, false);
        }

        var count = _far.Count;
        _far.Clear();
        SleptCounter.Inc(count);
        return count;
    }

    /// <summary>
    /// Whether a body is a loose item adrift in space: on no grid, not still flying from a throw, held by nothing, and not
    /// over a planet, where it has yet to fall.
    /// </summary>
    private bool Drifts(EntityUid uid, PhysicsComponent body, TransformComponent xform)
    {
        return xform.GridUid == null
               && xform.MapUid is { } map
               && xform.ParentUid == map
               && body.SleepingAllowed
               && _itemQuery.HasComp(uid)
               && !_mobQuery.HasComp(uid)
               && !_projectileQuery.HasComp(uid)
               && !_thrownQuery.HasComp(uid)
               && !_tetheredQuery.HasComp(uid)
               && !(_jointQuery.TryComp(uid, out var joints) && joints.JointCount > 0)
               && !_zMapQuery.HasComp(map)
               && !_transitQuery.HasComp(map);
    }

    /// <summary>Notes where every player's entity is, by map.</summary>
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

    /// <summary>Whether no player on the item's map is within range of it.</summary>
    private bool IsFar(EntityUid uid, TransformComponent xform)
    {
        if (!_players.TryGetValue(xform.MapID, out var players))
            return true;

        var position = _transform.GetWorldPosition(xform);
        foreach (var player in players)
        {
            if ((player - position).LengthSquared() <= _range * _range)
                return false;
        }

        return true;
    }
}
