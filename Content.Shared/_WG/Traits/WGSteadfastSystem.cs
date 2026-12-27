using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.Traits;

/// <summary>Limits how much a Steadfast body is slowed by its damage.</summary>
public sealed partial class WGSteadfastSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSteadfastComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGSteadfastComponent, ComponentShutdown>(OnShutdown);

        // Before worn clothing takes its share off the slowdown that is left.
        SubscribeLocalEvent<WGSteadfastComponent, ModifySlowOnDamageSpeedEvent>(OnModifySpeed,
            before: new[] { typeof(InventorySystem) });
    }

    private void OnStartup(Entity<WGSteadfastComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnShutdown(Entity<WGSteadfastComponent> ent, ref ComponentShutdown args)
    {
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnModifySpeed(Entity<WGSteadfastComponent> ent, ref ModifySlowOnDamageSpeedEvent args)
    {
        if (TryComp(ent, out DamageableComponent? damage))
            args.Speed = MathF.Max(args.Speed, SpeedAt(ent.Comp, damage.TotalDamage));
    }

    /// <summary>The share of its speed a Steadfast body keeps at this much total damage.</summary>
    private static float SpeedAt(WGSteadfastComponent steadfast, FixedPoint2 damage)
    {
        var reached = FixedPoint2.Zero;
        var speed = 1f;
        foreach (var (threshold, modifier) in steadfast.SpeedModifierThresholds)
        {
            if (damage < threshold || threshold <= reached)
                continue;

            reached = threshold;
            speed = modifier;
        }

        return speed;
    }
}
