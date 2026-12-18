namespace Content.Server._WG.ShipTactics;

/// <summary>How a ship fights beside others.</summary>
public enum WGTacticRole : byte
{
    /// <summary>A small hull: circles close, takes its turn at runs in, and falls back when it is hurt.</summary>
    Wolf,

    /// <summary>A large hull: stands off, circles slowly and keeps its best armed side on the target.</summary>
    Line,
}

/// <summary>What a ship of a pack is doing right now.</summary>
public enum WGTacticStance : byte
{
    /// <summary>Holding its ring round the target.</summary>
    Ring,

    /// <summary>Cutting in close for a pass.</summary>
    Run,

    /// <summary>Out of the fight for a while to let its shield and crew recover.</summary>
    Withdraw,
}

/// <summary>The arithmetic of a pack's attack, kept apart from the game so it can be tested alone.</summary>
public static class WGPackGeometry
{
    /// <summary>Filled tiles from which a hull fights as a line ship.</summary>
    public const int LineTiles = 420;

    /// <summary>The outer ring's radius as a multiple of the inner ring's.</summary>
    public const float OuterRing = 1.45f;

    /// <summary>A run's radius as a share of the ring's.</summary>
    public const float RunIn = 0.6f;

    /// <summary>How far out a hurt ship falls back, as a multiple of the ring's radius.</summary>
    public const float FallBack = 2.4f;

    /// <summary>A line ship's stand-off as a multiple of the ring's radius, and the metres it is held between.</summary>
    public const float StandOff = 2.2f;
    public const float StandOffMin = 500f;
    public const float StandOffMax = 800f;

    /// <summary>The least a line ship stands outside the wolves' outer ring, as a multiple of that ring.</summary>
    public const float LineClear = 1.2f;

    /// <summary>The share of its guns' reach a ship stays inside whatever its stance.</summary>
    public const float ReachShare = 0.7f;

    /// <summary>A ring closes to this share of its radius once the target has lost its engines.</summary>
    public const float CloseIn = 0.8f;

    private const float PaceGain = 0.5f;
    private const float PaceMin = 0.65f;
    private const float PaceMax = 1.3f;

    /// <summary>The role a hull of this many filled tiles takes.</summary>
    public static WGTacticRole Role(int tiles) => tiles >= LineTiles ? WGTacticRole.Line : WGTacticRole.Wolf;

    /// <summary>The ring a wolf flies, by its place among the pack's wolves: one ring for two, inner and outer by turns for more.</summary>
    public static int Ring(int index, int wolves) => wolves <= 2 ? 0 : index % 2;

    /// <summary>Whether a ship flies its orbit clockwise: the inner ring does not, the outer ring and line ships do.</summary>
    public static bool Clockwise(WGTacticRole role, int ring) => role == WGTacticRole.Line || ring != 0;

    /// <summary>
    /// The orbit radius a ship holds, before hull clearance. <paramref name="reach"/> is how far its guns carry, or
    /// 0 when unknown.
    /// </summary>
    public static float Radius(WGTacticRole role, WGTacticStance stance, int ring, float baseRadius, float reach, bool crippled = false)
    {
        var radius = stance switch
        {
            WGTacticStance.Withdraw => baseRadius * FallBack,
            WGTacticStance.Run => baseRadius * RunIn,
            _ when role == WGTacticRole.Line => MathF.Max(Math.Clamp(baseRadius * StandOff, StandOffMin, StandOffMax),
                baseRadius * OuterRing * LineClear),
            _ => baseRadius * (ring == 0 ? 1f : OuterRing) * (crippled ? CloseIn : 1f),
        };

        // A ship that has fallen back is not there to shoot; every other stance keeps the target under its guns.
        if (stance == WGTacticStance.Withdraw || !(reach > 0f && reach < float.MaxValue))
            return radius;

        // Short guns draw both rings in together, so the two never close onto one radius and meet head-on.
        var limit = reach * ReachShare;
        var outer = baseRadius * OuterRing * (crippled ? CloseIn : 1f);
        if (role == WGTacticRole.Wolf && stance == WGTacticStance.Ring && outer > limit)
            radius *= limit / outer;

        return MathF.Min(radius, limit);
    }

    /// <summary>
    /// How much faster or slower than its ring's speed a ship flies to even out the gaps: above 1 with more room
    /// ahead of it than behind, below 1 with less.
    /// </summary>
    public static float Pace(float ahead, float behind, int ships)
    {
        if (ships < 2)
            return 1f;

        var even = MathF.Tau / ships;
        return Math.Clamp(1f + PaceGain * (ahead - behind) / even, PaceMin, PaceMax);
    }

    /// <summary>
    /// For each ship of a ring, by its bearing from the target in radians, the angle to the next ship the way the
    /// ring turns and to the one behind it.
    /// </summary>
    public static (float Ahead, float Behind)[] Gaps(IReadOnlyList<float> bearings, bool clockwise)
    {
        var count = bearings.Count;
        var gaps = new (float Ahead, float Behind)[count];
        if (count < 2)
        {
            for (var i = 0; i < count; i++)
                gaps[i] = (MathF.Tau, MathF.Tau);
            return gaps;
        }

        for (var i = 0; i < count; i++)
        {
            var ahead = MathF.Tau;
            var behind = MathF.Tau;
            for (var j = 0; j < count; j++)
            {
                if (i == j)
                    continue;

                // Counter-clockwise is the way bearings grow.
                var forward = Wrap(clockwise ? bearings[i] - bearings[j] : bearings[j] - bearings[i]);
                ahead = MathF.Min(ahead, forward);
                behind = MathF.Min(behind, MathF.Tau - forward);
            }

            gaps[i] = (ahead, behind);
        }

        return gaps;
    }

    /// <summary>An angle brought into 0 to a full turn, a full turn for none.</summary>
    private static float Wrap(float angle)
    {
        angle %= MathF.Tau;
        if (angle <= 0f)
            angle += MathF.Tau;
        return angle;
    }
}
