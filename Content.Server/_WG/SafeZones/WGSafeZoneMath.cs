using System.Numerics;

namespace Content.Server._WG.SafeZones;

/// <summary>The sums behind a safe zone's beam.</summary>
public static class WGSafeZoneMath
{
    /// <summary>The headings tried for a held ship, in degrees off straight out: the nearest to it first, never straight back in.</summary>
    public static readonly float[] Turns = { 0f, 22.5f, -22.5f, 45f, -45f, 67.5f, -67.5f, 90f, -90f, 112.5f, -112.5f, 135f, -135f };

    /// <summary>
    /// How far from the middle of the station a ship is let go: its whole hull past the edge, or a way further off if it
    /// was already out there.
    /// </summary>
    public static float ReleaseDistance(float distance, float hullRadius, float zoneRadius, float clearance, float pushOut)
    {
        var clear = zoneRadius + hullRadius + clearance;
        return distance < clear ? clear : distance + pushOut;
    }

    /// <summary>A velocity moved towards another by no more than a step.</summary>
    public static Vector2 Approach(Vector2 current, Vector2 target, float step)
    {
        var change = target - current;
        var length = change.Length();
        return length <= step ? target : current + change / length * step;
    }

    /// <summary>A spin slowed by no more than a step.</summary>
    public static float Slow(float spin, float step)
    {
        return MathF.Abs(spin) <= step ? 0f : spin - MathF.Sign(spin) * step;
    }

    /// <summary>The velocity a turning body gives a point at an offset from its middle.</summary>
    public static Vector2 SpinVelocity(float spin, Vector2 offset)
    {
        return new Vector2(-spin * offset.Y, spin * offset.X);
    }
}
