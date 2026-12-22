using Robust.Shared.Physics.Components;

namespace Content.Client._WG.CombatConsole;

/// <summary>A ship's own motion, read off its grid, for the gauges on the helm and the gunnery console.</summary>
public static class WGMotionGauge
{
    public const int Speed = -1;
    public const int Lateral = 0;
    public const int Forward = 1;
    public const int Turn = 2;

    /// <summary>The ship's speed, drift along one of its axes or turn rate, or no signal without a ship.</summary>
    public static WGGaugeReading Read(IEntityManager entities, SharedTransformSystem transforms, EntityUid? ship, int axis)
    {
        double? value = null;
        if (entities.TryGetComponent(ship, out PhysicsComponent? physics) &&
            entities.TryGetComponent(ship, out TransformComponent? transform))
        {
            var velocity = (-transforms.GetWorldRotation(transform)).RotateVec(physics.LinearVelocity);
            value = axis switch { Speed => velocity.Length(), Lateral => velocity.X, Forward => velocity.Y,
                _ => -MathHelper.RadiansToDegrees(physics.AngularVelocity) };
        }
        var limit = WGGaugeScale.Ceiling(Math.Abs(value ?? 0), axis == Turn ? 90 : 100);
        return WGGaugeReading.Number(value, axis == Speed ? 0 : -limit, limit,
            axis == Turn ? "wg-gauge-unit-turn" : "wg-gauge-unit-speed", 1);
    }
}
