using System.Numerics;

namespace Content.Server._WG.NpcCrew;

/// <summary>The arithmetic of telling a missile that will hit a hull from one that will pass it, kept apart from the game so it can be tested alone.</summary>
public static class WGMissileThreat
{
    /// <summary>How far off a missile is taken for a threat, in metres.</summary>
    public const float Watch = 1500f;

    /// <summary>How soon, in seconds, one that is not locked on the hull must reach it to count.</summary>
    public const float Warning = 8f;

    /// <summary>How wide of the hull, in metres, one that is not locked on it may pass and still count.</summary>
    public const float Margin = 40f;

    /// <summary>The least closing speed, in m/s, a missile's time to impact is reckoned at.</summary>
    private const float SlowClosing = 30f;

    /// <summary>
    /// Seconds until a missile reaches a hull, or null when it is no threat to it. One locked on the hull is a threat
    /// whichever way it points just now; any other only on a course that takes it into the hull or close by.
    /// </summary>
    /// <param name="offset">The missile's place as seen from the middle of the hull.</param>
    /// <param name="velocity">Its velocity as seen from the hull.</param>
    /// <param name="radius">The hull's radius.</param>
    /// <param name="locked">Whether its seeker is on the hull.</param>
    public static float? Impact(Vector2 offset, Vector2 velocity, float radius, bool locked)
    {
        var distance = offset.Length();
        if (distance > Watch + radius)
            return null;

        var closing = distance > 0.01f ? -Vector2.Dot(offset, velocity) / distance : 0f;
        var time = MathF.Max(distance - radius, 0f) / MathF.Max(closing, SlowClosing);
        if (locked)
            return time;

        if (closing <= 0f || time > Warning)
            return null;

        var nearest = -Vector2.Dot(offset, velocity) / velocity.LengthSquared();
        return (offset + velocity * nearest).Length() <= radius + Margin ? time : null;
    }
}
