using Content.Server.Shuttles.Components;
using Content.Shared._WG.Shuttles;
using Robust.Shared.Physics.Components;

namespace Content.Server.Physics.Controllers;

public sealed partial class MoverController
{
    [Dependency] private EntityQuery<WGTurnLimitComponent> _wgTurnLimitQuery = default!;

    /// <summary>The fastest a ship may turn itself, in radians a second.</summary>
    private float WgMaxTurnRate(EntityUid shuttle)
    {
        return _wgTurnLimitQuery.TryComp(shuttle, out var limit)
            ? MathF.Min(MathHelper.DegreesToRadians(limit.Degrees), ShuttleComponent.MaxAngularVelocity)
            : ShuttleComponent.MaxAngularVelocity;
    }

    /// <summary>
    /// Cuts the turning torque so this step ends inside the helm's turn limit. A ship already past the limit slows with the
    /// thrust it has instead of stopping dead.
    /// </summary>
    private float WgLimitTurn(EntityUid uid, ShuttleComponent shuttle, PhysicsComponent body, float torque, float torqueMul)
    {
        if (torqueMul <= 0f || !_wgTurnLimitQuery.HasComp(uid))
            return torque;

        var max = WgMaxTurnRate(uid);
        torque = Math.Clamp(torque, (-max - body.AngularVelocity) / torqueMul, (max - body.AngularVelocity) / torqueMul);
        var available = MathF.Abs(GetTorque(shuttle));
        return Math.Clamp(torque, -available, available);
    }
}
