using System.Numerics;
using Content.Server.Shuttles.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server.Physics.Controllers;

public sealed partial class MoverController
{
    /// <summary>
    /// What scales a ship's linear thrust whichever way it pushes: the speed thrust falls off at, its shield field and
    /// modules, and its lift, cargo and pilot.
    /// </summary>
    public readonly record struct WgThrustFactors(float TopSpeed, float Thrust, float Maneuvering);

    /// <summary>Looks up a ship's thrust factors. They hold until something about the ship changes, so for one turn of steering.</summary>
    public WgThrustFactors WgGetThrustFactors(EntityUid grid)
    {
        return new WgThrustFactors(WgTopSpeedFactor(grid), WgShieldThrustFactor(grid), WgAtmosphereManeuvering(grid));
    }

    /// <summary>Shuttle acceleration in a given local direction, with the ship's thrust factors already looked up.</summary>
    public Vector2 WgGetDirectionAccel(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body, TransformComponent xform,
        in WgThrustFactors factors)
    {
        return GetDirectionThrust(dir, shuttle, body, xform, factors) * body.InvMass;
    }

    /// <summary>Shuttle acceleration in a given world direction, with the ship's thrust factors already looked up.</summary>
    public Vector2 WgGetWorldDirectionAccel(Vector2 dir, ShuttleComponent shuttle, PhysicsComponent body,
        TransformComponent xform, in WgThrustFactors factors)
    {
        var local = (-xform.LocalRotation).RotateVec(dir);
        return xform.LocalRotation.RotateVec(GetDirectionThrust(local, shuttle, body, xform, factors)) * body.InvMass;
    }
}
