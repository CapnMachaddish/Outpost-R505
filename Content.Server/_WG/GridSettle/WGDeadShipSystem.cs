using System.Numerics;
using Content.Server._CE.ZLevels.Core.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Planets.Hop;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.TractorBeam;
using Content.Shared.Movement.Events;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.GridSettle;

/// <summary>Server cvars for <see cref="WGDeadShipSystem"/>.</summary>
[CVarDefs]
public sealed class WGDeadShipCVars
{
    /// <summary>How far from Central, in metres, a ship with no working thruster is slowed to a stop; 0 lets them all drift.</summary>
    public static readonly CVarDef<float> Range =
        CVarDef.Create("wg.grid_settle.dead_ship_range", 30000f, CVar.SERVERONLY);
}

/// <summary>
/// Slows a crewed ship with no working thruster once it is past every station, so it can be found instead of drifting
/// on for good. Only a few ships are looked at each second.
/// </summary>
public sealed partial class WGDeadShipSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlayerShipSystem _playerShips = default!;

    /// <summary>Least friction modifier of a dead ship: 30 m/s wears off in about three and a half minutes.</summary>
    private const float MinModifier = 0.125f;

    /// <summary>Speed in m/s under which a dead ship is stopped outright.</summary>
    private const float StopSpeed = 0.2f;

    /// <summary>Most ships looked at each second.</summary>
    private const int BatchSize = 5;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Least time between two listings of the moving ships.</summary>
    private static readonly TimeSpan ListInterval = TimeSpan.FromSeconds(10);

    private readonly Queue<EntityUid> _queue = new();
    private float _range;
    private TimeSpan _next;
    private TimeSpan _nextList;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, WGDeadShipCVars.Range, value => _range = value, true);
        // After the shuttle's own damping, which is next to nothing with the inertia dampeners off.
        SubscribeLocalEvent<WGDeadShipComponent, TileFrictionEvent>(OnFriction, after: new[] { typeof(ShuttleSystem) });
    }

    private void OnFriction(Entity<WGDeadShipComponent> ent, ref TileFrictionEvent args)
    {
        // A jump can start between two checks.
        if (!HasComp<FTLComponent>(ent))
            args.Modifier = MathF.Max(args.Modifier, MinModifier);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;

        // The slowed ones are few, and one that gets its engines back is let go at once.
        var slowed = EntityQueryEnumerator<WGDeadShipComponent, PhysicsComponent>();
        while (slowed.MoveNext(out var uid, out _, out var body))
        {
            if (!IsDead(uid))
                RemCompDeferred<WGDeadShipComponent>(uid);
            else if (body.LinearVelocity != Vector2.Zero && body.LinearVelocity.LengthSquared() < StopSpeed * StopSpeed)
                _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
        }

        for (var i = 0; i < BatchSize && _queue.TryDequeue(out var ship); i++)
        {
            if (!TerminatingOrDeleted(ship) && IsDead(ship))
                EnsureComp<WGDeadShipComponent>(ship);
        }

        if (_queue.Count > 0 || now < _nextList || _range <= 0f)
            return;

        _nextList = now + ListInterval;
        var moving = EntityQueryEnumerator<ShuttleComponent, PhysicsComponent>();
        while (moving.MoveNext(out var uid, out _, out var body))
        {
            if (body.Awake && body.BodyType == BodyType.Dynamic && body.LinearVelocity.LengthSquared() > StopSpeed * StopSpeed)
                _queue.Enqueue(uid);
        }
    }

    /// <summary>
    /// Whether a ship is adrift: far out with no working thruster, not docked, towed, jumping or in planet flight, and not
    /// an encounter's.
    /// </summary>
    public bool IsDead(EntityUid ship)
    {
        if (_range <= 0f
            || !TryComp<ShuttleComponent>(ship, out var shuttle)
            || !TryComp<PhysicsComponent>(ship, out var body)
            || body.BodyType != BodyType.Dynamic
            || HasComp<FTLComponent>(ship)
            || HasComp<WGPlanetHopComponent>(ship)
            || HasComp<CEZGridFallerComponent>(ship)
            || HasComp<WGEncounterGridComponent>(ship)
            || TryComp<JointComponent>(ship, out var joints) && joints.JointCount > 0)
            return false;

        foreach (var thrusters in shuttle.LinearThrusters)
        {
            if (thrusters.Count > 0)
                return false;
        }

        var xform = Transform(ship);
        return TryComp<WGLatticeFieldComponent>(xform.MapUid, out var field)
               && Vector2.DistanceSquared(_transform.GetWorldPosition(xform), field.CentralCentre) > _range * _range
               && _playerShips.IsPlayerShip(ship)
               && !HeldByBeam(ship);
    }

    /// <summary>Whether a tractor beam has hold of a ship. It pulls without a joint, unlike a tether.</summary>
    private bool HeldByBeam(EntityUid ship)
    {
        var beams = EntityQueryEnumerator<TractorBeamEmitterComponent>();
        while (beams.MoveNext(out var beam))
        {
            if (beam.Active && beam.Target == ship)
                return true;
        }

        return false;
    }
}
