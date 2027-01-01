using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Ghost; // Frontier
using Content.Shared._WG.MappingMode; // WOLFGATE(MappingMode)
using Prometheus;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using DependencyAttribute = Robust.Shared.IoC.DependencyAttribute;
using Robust.Shared.Map.Components;
using Prometheus;
using DroneConsoleComponent = Content.Server.Shuttles.DroneConsoleComponent;

namespace Content.Server.Physics.Controllers;

public sealed partial class MoverController : SharedMoverController
{
    private static readonly Gauge ActiveMoverGauge = Metrics.CreateGauge(
        "physics_active_mover_count",
        "Amount of ActiveInputMovers being processed by MoverController");

    // WOLFGATE(Performance) START: gauge of sleeping movers skipped
    private static readonly Gauge WGIdleSkippedGauge = Metrics.CreateGauge(
        "wg_physics_idle_mover_skipped",
        "ActiveInputMovers skipped by MoverController for being asleep with no input");
    // WOLFGATE END

    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrusterSystem _thruster = default!;

    // WOLFGATE(Performance): HandleShuttlePilot no longer collects the pilots
    // private Dictionary<EntityUid, (ShuttleComponent, List<(EntityUid, PilotComponent, InputMoverComponent, TransformComponent)>)> _shuttlePilots = new();

    [Dependency] private EntityQuery<ActiveInputMoverComponent> _activeQuery = default!;
    [Dependency] private Content.Server._WG.Dormancy.WGDormancySystem _wgDormancy = default!; // WOLFGATE(Dormancy): skips movers at rest nobody is near
    [Dependency] private EntityQuery<DroneConsoleComponent> _droneQuery = default!;
    [Dependency] private EntityQuery<ShuttleComponent> _shuttleQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;
    [Dependency] private EntityQuery<WGMappingObserverComponent> _wgMapperQuery = default!; // WOLFGATE(MappingMode)
    [Dependency] private EntityQuery<ActorComponent> _wgActorQuery = default!; // WOLFGATE(Performance): idle-mover skip
    private int _wgIdleSkipped; // WOLFGATE(Performance): movers skipped this tick for being asleep with no input
    private readonly List<ShuttleInput> _wgShuttleInputs = new(); // WOLFGATE(Performance): reused by HandleShuttleMovement
    private readonly List<EntityUid> _wgLostPilots = new(); // WOLFGATE(Performance): reused by HandleShuttleMovement

    // Not needed for persistence; just used to save an alloc
    private readonly HashSet<EntityUid> _seenMovers = [];
    private readonly HashSet<EntityUid> _seenRelayMovers = [];
    private readonly List<Entity<InputMoverComponent>> _moversToUpdate = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActiveInputMoverComponent, EntityPausedEvent>(OnEntityPaused);
        SubscribeLocalEvent<InputMoverComponent, EntityUnpausedEvent>(OnEntityUnpaused);

        SubscribeLocalEvent<RelayInputMoverComponent, PlayerAttachedEvent>(OnRelayPlayerAttached);
        SubscribeLocalEvent<RelayInputMoverComponent, PlayerDetachedEvent>(OnRelayPlayerDetached);
        SubscribeLocalEvent<InputMoverComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<InputMoverComponent, PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<PilotComponent, GetShuttleInputsEvent>(OnPilotGetInputs); // Mono

        SubscribeLocalEvent<PilotedShuttleComponent, StartCollideEvent>(PilotedShuttleRelayEvent<StartCollideEvent>); // Mono
        WGInitializeParking(); // WOLFGATE(Performance): idle movers leave the update list until woken
    }

    private void OnEntityPaused(Entity<ActiveInputMoverComponent> ent, ref EntityPausedEvent args)
    {
        // Become unactive [sic] if we don't have PhysicsComp.IgnorePaused
        if (PhysicsQuery.TryComp(ent, out var phys) && phys.IgnorePaused)
            return;
        RemCompDeferred<ActiveInputMoverComponent>(ent);
    }

    private void OnEntityUnpaused(Entity<InputMoverComponent> ent, ref EntityUnpausedEvent args)
    {
        UpdateMoverStatus((ent, ent.Comp));
    }

    protected override void OnMoverStartup(Entity<InputMoverComponent> ent, ref ComponentStartup args)
    {
        base.OnMoverStartup(ent, ref args);
        UpdateMoverStatus((ent, ent.Comp));
    }

    protected override void OnTargetRelayShutdown(Entity<MovementRelayTargetComponent> ent, ref ComponentShutdown args)
    {
        base.OnTargetRelayShutdown(ent, ref args);
        UpdateMoverStatus((ent, null, ent.Comp));
    }

    protected override void UpdateMoverStatus(Entity<InputMoverComponent?, MovementRelayTargetComponent?> ent)
    {
        // Track that we aren't in a loop of movement relayers
        _seenMovers.Clear();
        while (true)
        {
            if (!MoverQuery.Resolve(ent, ref ent.Comp1, logMissing: false))
            {
                RemCompDeferred<ActiveInputMoverComponent>(ent);
                break;
            }

            var meta = MetaData(ent);
            if (Terminating(ent, meta))
                break;

            ActiveInputMoverComponent? activeMover = null;
            if (!meta.EntityPaused
                || PhysicsQuery.TryComp(ent, out var phys) && phys.IgnorePaused)
                activeMover = EnsureComp<ActiveInputMoverComponent>(ent);

            // If we're a relay target, make sure our drivers are InputMovers
            if (RelayTargetQuery.Resolve(ent, ref ent.Comp2, logMissing: false)
                // In case we're called from ComponentShutdown:
                && ent.Comp2.LifeStage <= ComponentLifeStage.Running
                && Exists(ent.Comp2.Source)
                && !_seenMovers.Contains(ent.Comp2.Source))
            {
                if (ent.Comp2.Source == ent.Owner)
                {
                    Log.Error($"Entity {ToPrettyString(ent)} is attempting to relay movement to itself!");
                    break;
                }

                if (activeMover is not null)
                    activeMover.RelayedFrom = ent.Comp2.Source;

                ent = ent.Comp2.Source;
                _seenMovers.Add(ent);
                continue;
            }

            // No longer a well-defined relay target
            if (activeMover is not null)
                activeMover.RelayedFrom = null;

            break;
        }
    }

    private void OnRelayPlayerAttached(Entity<RelayInputMoverComponent> entity, ref PlayerAttachedEvent args)
    {
        if (MoverQuery.TryGetComponent(entity.Comp.RelayEntity, out var inputMover))
            SetMoveInput((entity.Comp.RelayEntity, inputMover), MoveButtons.None);
    }

    private void OnRelayPlayerDetached(Entity<RelayInputMoverComponent> entity, ref PlayerDetachedEvent args)
    {
        if (MoverQuery.TryGetComponent(entity.Comp.RelayEntity, out var inputMover))
            SetMoveInput((entity.Comp.RelayEntity, inputMover), MoveButtons.None);
    }

    private void OnPlayerAttached(Entity<InputMoverComponent> entity, ref PlayerAttachedEvent args)
    {
        SetMoveInput(entity, MoveButtons.None);
    }

    private void OnPlayerDetached(Entity<InputMoverComponent> entity, ref PlayerDetachedEvent args)
    {
        SetMoveInput(entity, MoveButtons.None);
    }

    private void OnPilotGetInputs(Entity<PilotComponent> entity, ref GetShuttleInputsEvent args)
    {
        args.GotInput = true;

        // WOLFGATE(AiCockpit) START: nobody steers the ship while its AI steers its view, with the facing key neither
        if (HasComp<Content.Shared._WG.AiCockpit.WGAiFreeEyeComponent>(entity))
            return;
        // WOLFGATE END

        if (Paused(args.ShuttleUid) || !CanPilot(args.ShuttleUid) || !HasComp<PhysicsComponent>(args.ShuttleUid))
            return;

        var input = GetPilotVelocityInput(entity.Comp);
        WgFaceCursor(entity, args.ShuttleUid, args.FrameTime, ref input); // WOLFGATE(ShipFacing): the facing key turns the ship toward the cursor
        // don't slow down the ship if we're just looking at the console with zero input
        if (input.Brakes == 0f && input.Rotation == 0f && input.Strafe.LengthSquared() == 0f)
            return;

        args.Input = input;
        args.SetMaxVelocity = entity.Comp.SetMaxVelocity;
    }

    private void PilotedShuttleRelayEvent<TEvent>(Entity<PilotedShuttleComponent> entity, ref TEvent args)
    {
        foreach (var pilot in entity.Comp.InputSources)
        {
            var relayEv = new PilotedShuttleRelayedEvent<TEvent>(args);
            RaiseLocalEvent(pilot, ref relayEv);
        }
    }

    protected override bool CanSound()
    {
        return true;
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        WGWakeParked(); // WOLFGATE(Performance): woken movers rejoin before the walk

        // We use _seenMovers here as well as in UpdateMoverStatus—this means we
        // cannot have any events get fired while we use it in this while loop.
        _seenMovers.Clear();
        _moversToUpdate.Clear();
        _wgIdleSkipped = 0; // WOLFGATE(Performance): reset idle-skip counter

        // Don't use EntityQueryEnumerator because admin ghosts have to move on
        // paused maps. Pausing movers is handled via ActiveInputMoverComponent.
        var inputQueryEnumerator = AllEntityQuery<ActiveInputMoverComponent, InputMoverComponent>();
        while (inputQueryEnumerator.MoveNext(out var uid, out var activeComp, out var moverComp))
        {
            // WOLFGATE(MappingMode) START: mapping observers move on their paused session maps like admin ghosts
            // if (IsPaused(uid) && !_ghostQuery.HasComp(uid)) // Frontier: Skip processing paused entities. Ghosts are excepted for mapping reasons
            if (IsPaused(uid) && !_ghostQuery.HasComp(uid) && !_wgMapperQuery.HasComp(uid))
            // WOLFGATE END
                continue; // Frontier

            // WOLFGATE(Performance) START: a sleeping, input-less, player-less mover has nothing to move
            if (activeComp.RelayedFrom == null
                && WGIdleInput(moverComp)
                && !_wgActorQuery.HasComp(uid)
                && PhysicsQuery.TryComp(uid, out var wgBody)
                && !wgBody.Awake)
            {
                _wgIdleSkipped++;
                WGQueuePark(uid);
                continue;
            }

            // A player at rest is skipped too, but stays on the list: turning the camera wakes nothing.
            if (activeComp.RelayedFrom == null && WGTryRest((uid, moverComp)))
            {
                _wgIdleSkipped++;
                continue;
            }
            // WOLFGATE END

            // WOLFGATE(Dormancy) START: an NPC at rest with no input on planet ground no player is near has nothing to move
            if (activeComp.RelayedFrom == null && moverComp.HeldMoveButtons == MoveButtons.None && _wgDormancy.MoverSleeps(uid))
                continue;
            // WOLFGATE END

            _seenRelayMovers.Clear(); // O(1) if already empty
            QueueRelaySources(activeComp.RelayedFrom);

            // If it's already inserted, that's fine—that means it'll still be
            // handled before its child movers
            AddMover((uid, moverComp));
        }

        ActiveMoverGauge.Set(_moversToUpdate.Count);
        WGParkQueued(); // WOLFGATE(Performance): parks idle movers and sets the skipped gauge

        foreach (var ent in _moversToUpdate)
        {
            HandleMobMovement(ent, frameTime);
        }

        HandleShuttlePilot(frameTime);

        HandleShuttleMovement(frameTime);
        return;

        // When we insert a chain of relay sources we have to flip its ordering
        // It's going to be extremely uncommon for a relay chain to be more than
        // one entity so we just recurse as needed.
        void QueueRelaySources(EntityUid? next)
        {
            // We only care if it's still a mover
            if (!_activeQuery.TryComp(next, out var nextActive)
                || !MoverQuery.TryComp(next, out var nextMover)
                || !_seenRelayMovers.Add(next.Value))
                return;

            Debug.Assert(next.Value != nextActive.RelayedFrom);

            // While it is (as of writing) currently true that this recursion
            // should always terminate due to RelayedFrom always being written
            // in a way that tracks if it's made a loop, we still take the extra
            // memory (and small time cost) of making sure via _seenRelayMovers.
            QueueRelaySources(nextActive.RelayedFrom);
            AddMover((next.Value, nextMover));
        }

        // Track inserts so we have ~ O(1) inserts without duplicates. Hopefully
        // it doesn't matter that both _seenMovers and _moversToUpdate are never
        // trimmed? They should be pretty memory light anyway, and in general
        // it'll be rare for there to be a decrease in movers.
        void AddMover(Entity<InputMoverComponent> entity)
        {
            if (!_seenMovers.Add(entity))
                return;

            _moversToUpdate.Add(entity);
        }
    }

    // Mono: make ShuttleInput
    public ShuttleInput GetPilotVelocityInput(PilotComponent component)
    {
        if (!Timing.InSimulation)
        {
            // Outside of simulation we'll be running client predicted movement per-frame.
            // So return a full-length vector as if it's a full tick.
            // Physics system will have the correct time step anyways.
            ResetSubtick(component);
            ApplyTick(component, 1f);
            return new ShuttleInput(component.CurTickStrafeMovement, component.CurTickRotationMovement, component.CurTickBraking);
        }

        float remainingFraction;

        if (Timing.CurTick > component.LastInputTick)
        {
            component.CurTickStrafeMovement = Vector2.Zero;
            component.CurTickRotationMovement = 0f;
            component.CurTickBraking = 0f;
            remainingFraction = 1;
        }
        else
        {
            remainingFraction = (ushort.MaxValue - component.LastInputSubTick) / (float)ushort.MaxValue;
        }

        ApplyTick(component, remainingFraction);

        // Logger.Info($"{curDir}{walk}{sprint}");
        return new ShuttleInput(component.CurTickStrafeMovement, component.CurTickRotationMovement, component.CurTickBraking);
    }

    private void ResetSubtick(PilotComponent component)
    {
        if (Timing.CurTick <= component.LastInputTick) return;

        component.CurTickStrafeMovement = Vector2.Zero;
        component.CurTickRotationMovement = 0f;
        component.CurTickBraking = 0f;
        component.LastInputTick = Timing.CurTick;
        component.LastInputSubTick = 0;
    }

    protected override void HandleShuttleInput(EntityUid uid, ShuttleButtons button, ushort subTick, bool state)
    {
        if (!PilotQuery.TryComp(uid, out var pilot) || pilot.Console == null)
            return;

        ResetSubtick(pilot);

        if (subTick >= pilot.LastInputSubTick)
        {
            var fraction = (subTick - pilot.LastInputSubTick) / (float)ushort.MaxValue;

            ApplyTick(pilot, fraction);
            pilot.LastInputSubTick = subTick;
        }

        var buttons = pilot.HeldButtons;

        if (state)
        {
            buttons |= button;
        }
        else
        {
            buttons &= ~button;
        }

        pilot.HeldButtons = buttons;
    }

    private static void ApplyTick(PilotComponent component, float fraction)
    {
        var x = 0;
        var y = 0;
        var rot = 0;
        int brake;

        if ((component.HeldButtons & ShuttleButtons.StrafeLeft) != 0x0)
        {
            x -= 1;
        }

        if ((component.HeldButtons & ShuttleButtons.StrafeRight) != 0x0)
        {
            x += 1;
        }

        component.CurTickStrafeMovement.X += x * fraction;

        if ((component.HeldButtons & ShuttleButtons.StrafeUp) != 0x0)
        {
            y += 1;
        }

        if ((component.HeldButtons & ShuttleButtons.StrafeDown) != 0x0)
        {
            y -= 1;
        }

        component.CurTickStrafeMovement.Y += y * fraction;

        if ((component.HeldButtons & ShuttleButtons.RotateLeft) != 0x0)
        {
            rot -= 1;
        }

        if ((component.HeldButtons & ShuttleButtons.RotateRight) != 0x0)
        {
            rot += 1;
        }

        component.CurTickRotationMovement += rot * fraction;

        if ((component.HeldButtons & ShuttleButtons.Brake) != 0x0)
        {
            brake = 1;
        }
        else
        {
            brake = 0;
        }

        component.CurTickBraking += brake * fraction;
    }

    #region mono
    //
    // Mono: all below code handling shuttle movement has been heavily modified by Monolith
    //

    /// <summary>
    /// Get a shuttle's torque.
    /// </summary>
    public float GetTorque(ShuttleComponent shuttle)
    {
        return shuttle.AngularThrust * shuttle.AngularMultiplier * WgShieldTurnFactor(shuttle.Owner); // WOLFGATE(ShipShields): a raised shield field slows the turn
    }

    /// <summary>
    /// Get a shuttle's angular acceleration.
    /// </summary>
    public float GetAngularAcceleration(ShuttleComponent shuttle, PhysicsComponent body)
    {
        return GetTorque(shuttle) * body.InvI;
    }

    /// <summary>
    /// Get shuttle thrust force in a given direction.
    /// Takes local direction.
    /// </summary>
    public Vector2 GetDirectionThrust(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body, TransformComponent xform)
    {
        // WOLFGATE(Performance) START: what holds for every direction can be looked up once and passed in
        return dir.Length() == 0f ? Vector2.Zero : GetDirectionThrust(dir, shuttle, body, xform, WgGetThrustFactors(xform.Owner));
    }

    /// <summary>Shuttle thrust force in a given local direction, with the ship's thrust factors already looked up.</summary>
    public Vector2 GetDirectionThrust(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body, TransformComponent xform, in WgThrustFactors factors)
    {
        // WOLFGATE END
        if (dir.Length() == 0f)
            return Vector2.Zero;

        dir.Normalize();

        var horizIndex = dir.X > 0 ? 1 : 3; // east else west
        var vertIndex = dir.Y > 0 ? 2 : 0; // north else south
        var horizThrust = shuttle.LinearThrust[horizIndex];
        var vertThrust = shuttle.LinearThrust[vertIndex];

        var horizScale = MathF.Abs(horizThrust / dir.X);
        var vertScale = MathF.Abs(vertThrust / dir.Y);
        // prevent NaNs
        dir *= dir.X == 0 ? vertScale : dir.Y == 0 ? horizScale : MathF.Min(horizScale, vertScale);

        var northAngle = xform.LocalRotation;
        var localVel = (-northAngle).RotateVec(body.LinearVelocity);

        // scale our velocity-wards component by 1 / (vel/basemax + 1)
        var dot = Vector2.Dot(dir, localVel);
        if (dot > 0f)
        {
            var velLenSq = localVel.LengthSquared();
            var dirCompVel = localVel * dot / velLenSq;
            var velRatio = localVel.Length() / (shuttle.BaseMaxLinearVelocity * factors.TopSpeed); // WOLFGATE(ShipModules): a ship module moves the speed thrust falls off at
            // less effect at lower velocities
            var exponent = velRatio * MathF.Pow(velRatio / (1f + velRatio), 3f);
            var scaledComp = dirCompVel / MathF.Pow(2f, exponent);
            dir = dir - dirCompVel + scaledComp;
        }

        dir *= factors.Thrust; // WOLFGATE(ShipShields): a raised shield field cuts linear thrust
        return dir * shuttle.AccelerationMultiplier * factors.Maneuvering; // WOLFGATE(Planets): planet lift and cargo load scale thrust
    }

    /// <summary>
    /// Get shuttle acceleration in a given direction.
    /// Takes local direction.
    /// </summary>
    public Vector2 GetDirectionAccel(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body, TransformComponent xform)
    {
        return GetDirectionThrust(dir, shuttle, body, xform) * body.InvMass;
    }

    /// <summary>
    /// Get shuttle thrust force in a given world direction.
    /// </summary>
    public Vector2 GetWorldDirectionThrust(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body, TransformComponent xform)
    {
        return xform.LocalRotation.RotateVec(GetDirectionThrust((-xform.LocalRotation).RotateVec(dir), shuttle, body, xform));
    }

    /// <summary>
    /// Get shuttle acceleration in a given world direction.
    /// </summary>
    public Vector2 GetWorldDirectionAccel(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body, TransformComponent xform)
    {
        return GetWorldDirectionThrust(dir, shuttle, body, xform) * body.InvMass;
    }

    private void HandleShuttleMovement(float frameTime)
    {
        _shuttlePropulsion.Clear(); // WOLFGATE(TractorBeam)
        // WOLFGATE(Performance) START: walk the piloted shuttles, not every grid's shuttle component, each physics step
        // var shuttleQuery = EntityQueryEnumerator<ShuttleComponent, PilotedShuttleComponent, PhysicsComponent>();
        // while (shuttleQuery.MoveNext(out var uid, out var shuttle, out var piloted, out var body))
        var shuttleQuery = EntityQueryEnumerator<PilotedShuttleComponent, ShuttleComponent, PhysicsComponent>();
        while (shuttleQuery.MoveNext(out var uid, out var piloted, out var shuttle, out var body))
        // WOLFGATE END
        {
            // WOLFGATE(Performance) START: two lists were allocated per shuttle per tick
            // var inputs = new List<ShuttleInput>();
            // // query all our pilots for input
            // var toRemove = new List<EntityUid>();
            var inputs = _wgShuttleInputs;
            inputs.Clear();
            var toRemove = _wgLostPilots;
            toRemove.Clear();
            // WOLFGATE END

            var angularMul = 0f;
            var accelMul = 0f;
            var setMaxVel = (float?)0f;
            foreach (var pilot in piloted.InputSources)
            {
                var inputsEv = new GetShuttleInputsEvent(frameTime, uid);
                RaiseLocalEvent(pilot, ref inputsEv);

                if (!inputsEv.GotInput)
                    toRemove.Add(pilot);
                else if (inputsEv.Input != null)
                {
                    inputs.Add(inputsEv.Input.Value);
                    angularMul += inputsEv.AngularMul;
                    accelMul += inputsEv.AccelMul;
                    if (setMaxVel != null && inputsEv.SetMaxVelocity != null)
                        setMaxVel += inputsEv.SetMaxVelocity;
                    else
                        setMaxVel = null;
                }
            }

            foreach (var remUid in toRemove)
            {
                piloted.InputSources.Remove(remUid);
            }

            shuttle.LastThrust = Vector2.Zero;

            var count = inputs.Count;
            piloted.ActiveSources = count;
            if (count == 0)
            {
                _thruster.DisableLinearThrusters(shuttle);
                _thruster.SetAngularThrust(shuttle, false); // WOLFGATE(TractorBeam)
                PhysicsSystem.SetSleepingAllowed(uid, body, true);
                shuttle.AngularMultiplier = shuttle.AccelerationMultiplier = 1f;
                continue;
            }
            // WOLFGATE(Performance) START: set below, once the inputs are known; idle helms let the hull sleep
            // PhysicsSystem.SetSleepingAllowed(uid, body, false);
            // WOLFGATE END

            // get the averaged input from all controllers
            var linearInput = Vector2.Zero;
            var angularInput = 0f;
            var brakeInput = 0f;
            foreach (var inp in inputs)
            {
                linearInput += inp.Strafe.LengthSquared() > 1 ? inp.Strafe.Normalized() : inp.Strafe;
                angularInput += MathHelper.Clamp(inp.Rotation, -1f, 1f);
                brakeInput += MathF.Min(inp.Brakes, 1f);
            }
            linearInput /= count;
            angularInput /= count;
            brakeInput /= count;
            // WOLFGATE(Performance) START: a hull whose pilots all give no input may sleep; thrust wakes it in ApplyForce
            PhysicsSystem.SetSleepingAllowed(uid, body,
                _wgIdleHelmSleep && linearInput == Vector2.Zero && angularInput == 0f && brakeInput == 0f);
            // WOLFGATE END

            angularMul /= count;
            accelMul /= count;
            if (setMaxVel != null)
                setMaxVel /= count;

            var linearBrakeInput = brakeInput; // WOLFGATE(TractorBeam)
            var angularBrakeInput = brakeInput; // WOLFGATE(TractorBeam)
            shuttle.AngularMultiplier = angularMul;
            shuttle.AccelerationMultiplier = accelMul;

            var forceBefore = body.Force; // WOLFGATE(TractorBeam)
            var torqueBefore = body.Torque; // WOLFGATE(TractorBeam)

            var shuttleNorthAngle = _transform.GetWorldRotation(uid);

            var xform = Transform(uid);

            // WOLFGATE(TractorBeam) START: Track linear/angular braking and show the correct counterthrust directions.
            // upstream original, kept for merges:
            // // handle movement: brake
            // if (brakeInput > 0f)
            // {
            //     if (body.LinearVelocity.Length() > 0f)
            //     {
            //         // Minimum brake velocity for a direction to show its thrust appearance.
            //         const float appearanceThreshold = 0.1f;
            //
            //         // Get velocity relative to the shuttle so we know which thrusters to fire
            //         var shuttleVelocity = (-shuttleNorthAngle).RotateVec(body.LinearVelocity);
            //         var force = GetDirectionThrust(-shuttleVelocity, shuttle, body, xform);
            //
            //         if (force.X < 0f)
            //         {
            //             _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.West);
            //             if (shuttleVelocity.X < -appearanceThreshold)
            //                 _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.East);
            //         }
            //         else if (force.X > 0f)
            //         {
            //             _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.East);
            //             if (shuttleVelocity.X > appearanceThreshold)
            //                 _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.West);
            //         }
            //
            //         if (shuttleVelocity.Y < 0f)
            //         {
            //             _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.South);
            //             if (shuttleVelocity.Y < -appearanceThreshold)
            //                 _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.North);
            //         }
            //         else if (shuttleVelocity.Y > 0f)
            //         {
            //             _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.North);
            //             if (shuttleVelocity.Y > appearanceThreshold)
            //                 _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.South);
            //
            //         }
            //
            //         var impulse = force * brakeInput * ShuttleComponent.BrakeCoefficient;
            //         impulse = shuttleNorthAngle.RotateVec(impulse);
            //         var maxForce = body.LinearVelocity.Length() * body.Mass / frameTime;
            //
            //         if (maxForce == 0f)
            //             impulse = Vector2.Zero;
            //         // Don't overshoot
            //         else if (impulse.Length() > maxForce)
            //             impulse = impulse.Normalized() * maxForce;
            //
            //         shuttle.LastThrust += impulse / body.FixturesMass;
            //         PhysicsSystem.ApplyForce(uid, impulse, body: body);
            //     }
            //     else
            //     {
            //         _thruster.DisableLinearThrusters(shuttle);
            //     }
            //
            //     if (body.AngularVelocity != 0f)
            //     {
            //         var torque = shuttle.AngularThrust * brakeInput * (body.AngularVelocity > 0f ? -1f : 1f) * ShuttleComponent.BrakeCoefficient;
            //         var torqueMul = body.InvI * frameTime;
            //
            //         if (body.AngularVelocity > 0f)
            //         {
            //             torque = MathF.Max(-body.AngularVelocity / torqueMul, torque);
            //         }
            //         else
            //         {
            //             torque = MathF.Min(-body.AngularVelocity / torqueMul, torque);
            //         }
            //
            //         if (!torque.Equals(0f))
            //         {
            //             PhysicsSystem.ApplyTorque(uid, torque, body: body);
            //             _thruster.SetAngularThrust(shuttle, true);
            //         }
            //     }
            //     else
            //     {
            //         _thruster.SetAngularThrust(shuttle, false);
            //     }
            // }

            // handle movement: brake
            if (linearBrakeInput > 0f || angularBrakeInput > 0f)
            {
                if (linearBrakeInput > 0f && body.LinearVelocity.Length() > 0f)
                {
                    // Minimum brake velocity for a direction to show its thrust appearance.
                    const float appearanceThreshold = 0.1f;

                    // Get velocity relative to the shuttle so we know which thrusters to fire
                    var shuttleVelocity = (-shuttleNorthAngle).RotateVec(body.LinearVelocity);
                    var force = GetDirectionThrust(-shuttleVelocity, shuttle, body, xform);

                    if (force.X < 0f && shuttleVelocity.X > appearanceThreshold)
                    {
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.East);
                        _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.West);
                    }
                    else if (force.X > 0f && shuttleVelocity.X < -appearanceThreshold)
                    {
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.West);
                        _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.East);
                    }
                    else
                    {
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.East);
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.West);
                    }

                    if (force.Y > 0f && shuttleVelocity.Y < -appearanceThreshold)
                    {
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.South);
                        _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.North);
                    }
                    else if (force.Y < 0f && shuttleVelocity.Y > appearanceThreshold)
                    {
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.North);
                        _thruster.EnableLinearThrustDirection(shuttle, DirectionFlag.South);
                    }
                    else
                    {
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.North);
                        _thruster.DisableLinearThrustDirection(shuttle, DirectionFlag.South);
                    }

                    var impulse = force * linearBrakeInput * ShuttleComponent.BrakeCoefficient;
                    impulse = shuttleNorthAngle.RotateVec(impulse);
                    var maxForce = body.LinearVelocity.Length() * body.Mass / frameTime;

                    if (maxForce == 0f)
                        impulse = Vector2.Zero;
                    // Don't overshoot
                    else if (impulse.Length() > maxForce)
                        impulse = impulse.Normalized() * maxForce;

                    shuttle.LastThrust += impulse / body.FixturesMass;
                    PhysicsSystem.ApplyForce(uid, impulse, body: body);
                }
                else
                {
                    _thruster.DisableLinearThrusters(shuttle);
                }

                if (angularBrakeInput > 0f && body.AngularVelocity != 0f)
                {
                    var torque = shuttle.AngularThrust * angularBrakeInput * (body.AngularVelocity > 0f ? -1f : 1f) * ShuttleComponent.BrakeCoefficient * WgShieldTurnFactor(uid); // WOLFGATE(ShipShields): a raised shield field slows the turn brake too
                    var torqueMul = body.InvI * frameTime;

                    if (body.AngularVelocity > 0f)
                    {
                        torque = MathF.Max(-body.AngularVelocity / torqueMul, torque);
                    }
                    else
                    {
                        torque = MathF.Min(-body.AngularVelocity / torqueMul, torque);
                    }

                    if (!torque.Equals(0f))
                    {
                        PhysicsSystem.ApplyTorque(uid, torque, body: body);
                        _thruster.SetAngularThrust(shuttle, true);
                    }
                }
                else
                {
                    _thruster.SetAngularThrust(shuttle, false);
                }
            }

            // WOLFGATE END
            if (linearInput.Length().Equals(0f))
            {
                if (linearBrakeInput.Equals(0f)) // WOLFGATE(TractorBeam)
                    _thruster.DisableLinearThrusters(shuttle);
            }
            else
            {
                var angle = linearInput.ToWorldAngle();
                var linearDir = angle.GetDir();
                var dockFlag = linearDir.AsFlag();

                var totalForce = GetDirectionThrust(linearInput, shuttle, body, xform);

                // Won't just do cardinal directions.
                foreach (var dir in ThrusterSystem.WGCardinalFlags) // WOLFGATE(Performance): Enum.GetValues allocated every tick per shuttle
                {
                    // Brain no worky but I just want cardinals
                    switch (dir)
                    {
                        case DirectionFlag.South:
                        case DirectionFlag.East:
                        case DirectionFlag.North:
                        case DirectionFlag.West:
                            break;
                        default:
                            continue;
                    }

                    if ((dir & dockFlag) == 0x0)
                        _thruster.DisableLinearThrustDirection(shuttle, dir);
                    else
                        _thruster.EnableLinearThrustDirection(shuttle, dir);
                }

                var localVel = (-shuttleNorthAngle).RotateVec(body.LinearVelocity);
                if (setMaxVel is { } speed && localVel.LengthSquared() != 0f && totalForce.LengthSquared() != 0f)
                {
                    // vector of max velocity we can be traveling with along current direction
                    var maxVelocity = localVel.Normalized() * speed;
                    // vector of max velocity we can be traveling with along wish-direction
                    var maxWishVelocity = totalForce.Normalized() * speed;
                    // if we're going faster than we can be, thrust to adjust our velocity to the max wish-direction velocity
                    if (localVel.Length() / maxVelocity.Length() > 0.999f)
                    {
                        var velDelta = maxWishVelocity - localVel;
                        var maxForceLength = velDelta.Length() * body.Mass / frameTime;
                        var appliedLength = MathF.Min(totalForce.Length(), maxForceLength);
                        totalForce = velDelta.Length() == 0 ? Vector2.Zero : velDelta.Normalized() * appliedLength;
                    }
                }

                totalForce = shuttleNorthAngle.RotateVec(totalForce);

                shuttle.LastThrust += totalForce / body.FixturesMass;
                if (totalForce.Length() > 0f)
                    PhysicsSystem.ApplyForce(uid, totalForce, body: body);
            }

            if (MathHelper.CloseTo(angularInput, 0f))
            {
                if (angularBrakeInput <= 0f) // WOLFGATE(TractorBeam)
                    _thruster.SetAngularThrust(shuttle, false);
            }
            else
            {
                var torque = GetTorque(shuttle) * -angularInput;

                // Need to cap the velocity if 1 tick of input brings us over cap so we don't continuously
                // edge onto the cap over and over.
                var torqueMul = body.InvI * frameTime;

                torque = WgLimitTurn(uid, shuttle, body, torque, torqueMul); // WOLFGATE(Shuttles): the helm's turn rate limit holds for every pilot and the autopilot
                torque = Math.Clamp(torque,
                    (-ShuttleComponent.MaxAngularVelocity - body.AngularVelocity) / torqueMul,
                    (ShuttleComponent.MaxAngularVelocity - body.AngularVelocity) / torqueMul);

                if (!torque.Equals(0f))
                {
                    PhysicsSystem.ApplyTorque(uid, torque, body: body);
                    _thruster.SetAngularThrust(shuttle, true);
                }
            }

            _shuttlePropulsion[uid] = (linearInput, angularInput, body.Force - forceBefore, body.Torque - torqueBefore); // WOLFGATE(TractorBeam)
        }
    }

    private void HandleShuttlePilot(float frameTime)
    {
        // WOLFGATE(Performance): a dictionary and lists were allocated each step only to call AddPilot
        // var newPilots = new Dictionary<EntityUid, (ShuttleComponent Shuttle, List<(EntityUid PilotUid, PilotComponent Pilot, InputMoverComponent Mover, TransformComponent ConsoleXform)>)>();

        // We just mark off their movement and the shuttle itself does its own movement
        var activePilotQuery = EntityQueryEnumerator<PilotComponent, InputMoverComponent>();
        while (activePilotQuery.MoveNext(out var uid, out var pilot, out var mover))
        {
            var consoleEnt = pilot.Console;

            // TODO: This is terrible. Just make a new mover and also make it remote piloting + device networks
            if (_droneQuery.TryComp(consoleEnt, out var cargoConsole))
                consoleEnt = cargoConsole.Entity;

            if (!XformQuery.TryComp(consoleEnt, out var xform))
                continue;

            var gridId = xform.GridUid;
            // This tries to see if the grid is a shuttle and if the console should work.
            if (!MapGridQuery.HasComp(gridId) ||
                !_shuttleQuery.TryGetComponent(gridId, out var shuttleComponent) ||
                !shuttleComponent.Enabled)
                continue;

            // WOLFGATE(Performance) START: registered here instead of through a dictionary of lists
            // if (!newPilots.TryGetValue(gridId.Value, out var pilots))
            // {
            //     pilots = (shuttleComponent, new List<(EntityUid, PilotComponent, InputMoverComponent, TransformComponent)>());
            //     newPilots[gridId.Value] = pilots;
            // }
            //
            // pilots.Item2.Add((uid, pilot, mover, xform));
            AddPilot(gridId.Value, uid);
        }

        // _shuttlePilots = newPilots;
        //
        //
        // // Collate all of the linear / angular velocites for a shuttle
        // // then do the movement input once for it.
        // foreach (var (shuttleUid, (shuttle, pilots)) in _shuttlePilots)
        // {
        //     foreach (var (pilotUid, _, _, _) in pilots)
        //     {
        //         AddPilot(shuttleUid, pilotUid);
        //     }
        // }
        // WOLFGATE END
    }

    /// <summary>
    /// Registers an entity as an input source for a shuttle.
    /// </summary>
    public void AddPilot(EntityUid shuttleUid, EntityUid pilot)
    {
        var shuttle = EnsureComp<PilotedShuttleComponent>(shuttleUid);
        shuttle.InputSources.Add(pilot);
    }

    #endregion

    // .NET 8 seem to miscompile usage of Vector2.Dot above. This manual outline fixes it pending an upstream fix.
    // See PR #24008
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float Vector2Dot(Vector2 value1, Vector2 value2)
    {
        return Vector2.Dot(value1, value2);
    }

    private bool CanPilot(EntityUid shuttleUid)
    {
        return !HasComp<PreventPilotComponent>(shuttleUid);
    }

}
