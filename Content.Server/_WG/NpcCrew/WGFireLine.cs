using System.Numerics;

namespace Content.Server._WG.NpcCrew;

/// <summary>The arithmetic of keeping ship guns off friendly hulls, kept apart from the game so it can be tested alone.</summary>
public static class WGFireLine
{
    /// <summary>How wide of the line of fire a friendly hull must be, in metres, before the gun's own spread.</summary>
    public const float Clearance = 4f;

    /// <summary>How far past the aim point the line must be clear, in metres.</summary>
    public const float Overshoot = 80f;

    /// <summary>How near the aim point a spared hull may be, for the heaviest ship rounds' blasts.</summary>
    public const float SplashRadius = 20f;

    /// <summary>The longest flight, in seconds, a friend's movement is predicted over.</summary>
    private const float MaxFlight = 6f;

    /// <summary>Where a round has to be laid to meet a target, seen from the firing ship.</summary>
    public static Vector2 Lead(Vector2 from, Vector2 target, Vector2 drift, float speed)
    {
        return target + drift * Flight(Vector2.Distance(from, target), speed);
    }

    /// <summary>
    /// Whether a round fired at a point endangers a friendly hull: the hull lies in the line of fire or within the
    /// blast at its end, where it is now or where it will be at any moment of the round's flight.
    /// </summary>
    /// <param name="from">The muzzle, in the world.</param>
    /// <param name="aim">Where the gun is laid, in the world.</param>
    /// <param name="speed">The round's speed; 0 for a beam, which arrives at once.</param>
    /// <param name="spread">How far off its line the gun may throw a round, in radians.</param>
    /// <param name="hull">The friend's bounds in its own frame.</param>
    /// <param name="world">The friend's frame to the world.</param>
    /// <param name="drift">The friend's velocity as seen from the firing ship.</param>
    public static bool Endangers(Vector2 from, Vector2 aim, float speed, float spread, Box2 hull, Matrix3x2 world, Vector2 drift)
    {
        var line = aim - from;
        var length = line.Length();
        if (length < 1f || !Matrix3x2.Invert(world, out var local))
            return false;

        var direction = line / length;
        var end = aim + direction * Overshoot;
        // The spread is taken at the hull's far end, where it is widest.
        var along = Vector2.TransformNormal(new Vector2(hull.Width / 2f, 0f), world);
        var across = Vector2.TransformNormal(new Vector2(0f, hull.Height / 2f), world);
        var ahead = Vector2.Dot(Vector2.Transform(hull.Center, world) - from, direction)
                    + MathF.Abs(Vector2.Dot(along, direction)) + MathF.Abs(Vector2.Dot(across, direction));
        var lane = Lane(ahead);
        var blast = hull.Enlarged(SplashRadius);
        // Seen from the friend, the round flies straight at its own speed less the friend's, so one line covers every
        // moment of the flight. Past the longest flight predicted, the friend is taken to stay where it had got to.
        var flight = Flight(length + Overshoot, speed);
        var seen = from + (direction * speed - drift) * flight;
        var landing = drift * Flight(length, speed);
        // The gun's spread is as wide as where the round meets the friend, further out when the friend is drawing away.
        var away = MathF.Max(Vector2.Dot(drift, direction), 0f);
        var meeting = away < speed ? MathF.Min(MathF.Max(ahead, 0f) / (speed - away), flight) : flight;
        var swept = Lane(ahead + away * meeting);
        return Crosses(from, end, local, lane)
               || flight > 0f && (Crosses(from, seen, local, swept) || Crosses(seen, end - drift * flight, local, swept))
               || blast.Contains(Vector2.Transform(aim, local)) || blast.Contains(Vector2.Transform(aim - landing, local));

        Box2 Lane(float distance) => hull.Enlarged(Clearance + MathF.Tan(spread) * Math.Clamp(distance, 0f, length + Overshoot));
    }

    private static float Flight(float distance, float speed) => speed > 1f ? MathF.Min(distance / speed, MaxFlight) : 0f;

    /// <summary>Whether a line between two points in the world crosses a box in another frame.</summary>
    private static bool Crosses(Vector2 from, Vector2 to, Matrix3x2 local, Box2 box)
    {
        var start = Vector2.Transform(from, local);
        var way = Vector2.Transform(to, local) - start;
        var (enter, leave) = (0f, 1f);
        return Clip(start.X, way.X, box.Left, box.Right, ref enter, ref leave)
               && Clip(start.Y, way.Y, box.Bottom, box.Top, ref enter, ref leave);
    }

    /// <summary>Narrows the part of a line that lies between two edges; false once none is left.</summary>
    private static bool Clip(float start, float way, float low, float high, ref float enter, ref float leave)
    {
        if (MathF.Abs(way) < 0.0001f)
            return start >= low && start <= high;

        var (near, far) = ((low - start) / way, (high - start) / way);
        if (near > far)
            (near, far) = (far, near);

        enter = MathF.Max(enter, near);
        leave = MathF.Min(leave, far);
        return enter <= leave;
    }
}
