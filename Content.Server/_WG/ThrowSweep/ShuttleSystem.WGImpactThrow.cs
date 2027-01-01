using System.Numerics;
using Content.Shared._WG.CCVar;
using Robust.Shared.Physics.Components;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleSystem
{
    /// <summary>
    /// Caps how hard a ship collision throws loose things: the throw vector is both their speed and how far they fly,
    /// and it used to be the ship's whole change of speed. A collision throws once for every point of contact, so what
    /// something is already doing counts towards the cap; at the cap this is zero, which throws nothing.
    /// </summary>
    private Vector2 WgCapImpactThrow(Vector2 throwVector, PhysicsComponent body)
    {
        var max = _cfg.GetCVar(ThrowSweepCVars.ImpactThrowMax);
        var length = throwVector.Length();
        if (max <= 0f || length <= 0f)
            return throwVector;

        var room = MathF.Max(0f, max - body.LinearVelocity.Length());
        return length <= room ? throwVector : throwVector / length * room;
    }
}
