using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.Ship;

/// <summary>
/// Lets a numob off any grid move. Paths need a floor, so in open space its moves go straight at their target, the
/// way the stock move task does for a move planned off a grid.
/// </summary>
public sealed partial class MobSpaceMoveSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobEvaGearSystem _eva = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedMoverController _mover = default!;

    /// <summary>Mobs this system switched to straight moves, so only those are switched back.</summary>
    private readonly HashSet<EntityUid> _straight = new();

    /// <summary>Mobs this system is braking, so their input is cleared once when they have stopped.</summary>
    private readonly HashSet<EntityUid> _braking = new();

    private EntityQuery<InputMoverComponent> _moverQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    public override void Initialize()
    {
        base.Initialize();

        _moverQuery = GetEntityQuery<InputMoverComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();
        UpdatesBefore.Add(typeof(NPCSteeringSystem));
        SubscribeLocalEvent<MobEvaGearComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<MobEvaGearComponent> ent, ref ComponentShutdown args)
    {
        _straight.Remove(ent);
        _braking.Remove(ent);
        _eva.StopJetpack(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_ai.Running)
            return;

        // Few mobs walk at once and most have the gear component, so the query starts from the walkers.
        var query = EntityQueryEnumerator<NPCSteeringComponent, MobEvaGearComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var steering, out var eva, out var xform))
        {
            if (!eva.FliesStraight)
                continue;

            if (xform.GridUid == null)
            {
                // The stock move wants a mob almost still before it counts as arrived, which a drifting mob never
                // is. Off a grid it has arrived once it is slow enough not to fly on through. A move that asks
                // for no braking keeps that.
                if (steering.InRangeMaxSpeed != null)
                    steering.InRangeMaxSpeed = eva.ArriveSpeed;

                if (steering.DirectMove)
                    continue;

                steering.DirectMove = true;
                // A path asked for before the switch would end the move when it comes back empty.
                steering.PathfindToken?.Cancel();
                steering.PathfindToken = null;
                steering.CurrentPath.Clear();
                steering.FailedPathCount = 0;
                if (steering.Status == SteeringStatus.NoPath)
                    steering.Status = SteeringStatus.Moving;

                _straight.Add(uid);
            }
            else if (_straight.Remove(uid))
            {
                steering.DirectMove = false;
            }
        }

        Brake();
    }

    /// <summary>
    /// A mob adrift with nowhere to go pushes against its own drift, the way a player with a jetpack stops itself
    /// after recoil. A deck with no gravity stops it no better than open space.
    /// </summary>
    private void Brake()
    {
        var query = EntityQueryEnumerator<MobEvaGearComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var eva, out var body))
        {
            // One that lies or stands still, as nearly all do, has nothing to brake and no brake to end.
            var velocity = body.LinearVelocity;
            if (velocity == Vector2.Zero && !eva.Braking && !_braking.Contains(uid))
                continue;

            if (!_moverQuery.TryGetComponent(uid, out var mover) || !_xformQuery.TryGetComponent(uid, out var xform))
                continue;

            // A brake once started goes on down to the stop speed, or the rest of the drift carries it off. A deck
            // stops the rest itself, and a pack held on over one never gets it under the stop speed.
            var limit = eva.Braking && xform.GridUid == null ? eva.JetStopSpeed : eva.JetDriftSpeed;
            var drifting = eva.FliesStraight
                && velocity.LengthSquared() > limit * limit
                // One push can carry it past still and back the other way. That counts as stopped.
                && !(eva.Braking && Vector2.Dot(velocity, eva.BrakeDrift) <= 0f)
                && !(TryComp<NPCSteeringComponent>(uid, out var steering) && steering.Status == SteeringStatus.Moving)
                && _eva.Floats((uid, eva), xform);

            if (drifting && !eva.Braking)
                eva.BrakeDrift = velocity;

            eva.Braking = drifting;
            if (!drifting)
            {
                // Steering owns the input of a mob that is moving somewhere.
                if (_braking.Remove(uid) && !HasComp<NPCSteeringComponent>(uid))
                    SetInput(mover, Vector2.Zero);

                continue;
            }

            _braking.Add(uid);
            var against = (-_mover.GetParentGridAngle(mover)).RotateVec(-velocity.Normalized());
            SetInput(mover, against);
        }
    }

    private void SetInput(InputMoverComponent mover, Vector2 direction)
    {
        mover.CurTickSprintMovement = direction;
        mover.LastInputTick = _timing.CurTick;
        mover.LastInputSubTick = ushort.MaxValue;
    }
}
