using System.Numerics;
using Content.Server._WG.CargoLoad;
using Content.Shared._WG.ShipModules;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>Runs the burn drive: pushes the ship hard along its nose for the module's duration.</summary>
public sealed partial class WGBurnDriveSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCargoLoadSystem _cargo = default!;
    [Dependency] private WGManeuveringJetsSystem _jets = default!;
    [Dependency] private WGShipModuleSystem _modules = default!;

    private static readonly TimeSpan PuffInterval = TimeSpan.FromSeconds(0.5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleLockEvent>(OnLock);
        SubscribeLocalEvent<WGShipModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
    }

    private void OnLock(ref WGShipModuleLockEvent args)
    {
        if (args.Lock == WGShipModuleLock.None && args.Module.Effect is WGBurnDriveEffect)
            args.Lock = _modules.MotionLock(args.Grid, true);
    }

    private void OnActivated(ref WGShipModuleActivatedEvent args)
    {
        if (args.Module.Effect is not WGBurnDriveEffect drive || !TryComp<PhysicsComponent>(args.Grid, out var body))
            return;

        var scale = MathF.Max(drive.ReferenceMass / MathF.Max(body.Mass, drive.ReferenceMass), drive.MinScale);
        var burn = EnsureComp<WGBurnDriveActiveComponent>(args.Grid);
        burn.Acceleration = drive.DeltaV * scale * _cargo.GetSpaceFactor(args.Grid)
                            / MathF.Max((float) args.Module.Duration.TotalSeconds, 0.1f);
        burn.MaxSpeed = drive.MaxSpeed;
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        if (args.Module.Effect is WGBurnDriveEffect)
            RemCompDeferred<WGBurnDriveActiveComponent>(args.Grid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGBurnDriveActiveComponent, PhysicsComponent>();
        while (query.MoveNext(out var grid, out var burn, out var body))
        {
            // A removal waits for the end of the tick.
            if (body.BodyType == BodyType.Static || burn.LifeStage > ComponentLifeStage.Running)
                continue;

            var nose = _transform.GetWorldRotation(grid).RotateVec(Vector2.UnitY);
            if (now >= burn.NextPuff)
            {
                burn.NextPuff = now + PuffInterval;
                _jets.Puff(grid, nose, (float) PuffInterval.TotalSeconds);
            }

            var step = MathF.Min(burn.Acceleration * frameTime, burn.MaxSpeed - Vector2.Dot(body.LinearVelocity, nose));
            if (step > 0f)
                _physics.ApplyLinearImpulse(grid, nose * step * body.Mass, body: body);
        }
    }
}

/// <summary>A burn drive running on a ship's grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBurnDriveActiveComponent : Component
{
    /// <summary>Push along the nose, in metres per second each second.</summary>
    [ViewVariables]
    public float Acceleration;

    /// <summary>Speed along the nose at which it stops pushing.</summary>
    [ViewVariables]
    public float MaxSpeed;

    /// <summary>When the thrusters next puff.</summary>
    [ViewVariables]
    public TimeSpan NextPuff;
}
