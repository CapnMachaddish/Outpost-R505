using System.Numerics;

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

    /// <summary>Ahead of a target that runs, to head it off.</summary>
    Block,

    /// <summary>Between the target and an unarmed ship of its own formation.</summary>
    Screen,

    /// <summary>Away from the pack's fight after an attacker that stands off from it.</summary>
    Hunt,

    /// <summary>Flying straight into the target with every gun that bears.</summary>
    Ram,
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

    /// <summary>How much deeper than a steady ship's an aggressive or reckless ship's run goes.</summary>
    public const float BoldRun = 0.8f;

    /// <summary>What a cautious ship adds to the hull share it falls back under, and the share of it an aggressive one waits for.</summary>
    public const float CautiousWithdraw = 0.15f;
    public const float AggressiveWithdraw = 0.6f;

    /// <summary>How much better another side must score before a ship turns to it, and the hits on one side that count as shot up.</summary>
    public const float FacingKeep = 0.15f;
    public const float WearFull = 6f;

    /// <summary>How far round from the pack's side of the target a pincer's wings take station, and the angle between ships of a wing.</summary>
    public const float PincerAngle = 1.75f;
    public const float PincerFan = 0.38f;

    /// <summary>The angle between wolves fanned out as a hammer, and between wolves on a target's stern.</summary>
    public const float HammerFan = 0.49f;
    public const float SternFan = 0.42f;

    /// <summary>Metres between line ships abreast.</summary>
    public const float LineSpacing = 160f;

    /// <summary>A slashing pack's waiting ring and its pass, as multiples of the ring.</summary>
    public const float SlashOut = 1.8f;
    public const float SlashIn = 0.5f;

    /// <summary>How far off the bow a bait holds and how close the others come to the stern, as multiples of the ring.</summary>
    public const float BaitOut = 1.7f;
    public const float SternIn = 0.9f;

    /// <summary>A wheel's one ring, and the ring the covering half of a pack giving ground holds, as multiples of the ring.</summary>
    public const float WheelRing = 1.3f;
    public const float CoverRing = 1.2f;

    /// <summary>How far in front of the ship it guards a screening ship holds, and the least it keeps from the threat as a share of its ring.</summary>
    public const float ScreenGap = 250f;
    public const float ScreenMin = 0.8f;

    /// <summary>How many times as great a threat another attacker must be before defenders leave the one they are on.</summary>
    public const float ThreatKeep = 1.3f;

    /// <summary>What a hit that reports no damage counts for, and the most line hulls an attacker's size counts as.</summary>
    public const float PlainHit = 20f;
    public const float ThreatSizeCap = 3f;

    /// <summary>How far towards an attacker nearer than its own ring a guard stands, as a share of the way.</summary>
    public const float GuardShare = 0.6f;

    /// <summary>The most ships that fight as a small pack: too few to cover one another while one goes in or falls back.</summary>
    public const int SmallPack = 2;

    /// <summary>
    /// How many of the pack's waits between runs a ship rests after its own: a lone ship runs in no more often than
    /// each ship of a pack of three does.
    /// </summary>
    public const float RunRest = 2f;

    /// <summary>How many times nearer than the pack's target another attacker must be before a small pack turns on it.</summary>
    public const float ThreatNearer = 1.5f;

    /// <summary>How far back under the stand-off mark the odds must come before a small pack closes in again, as a share of it.</summary>
    private const float StandOffEase = 0.8f;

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

    /// <summary>A ship's distance kept inside its guns' reach; <paramref name="reach"/> 0 or unknown leaves it as it is.</summary>
    public static float Limit(float radius, float reach)
    {
        return reach > 0f && reach < float.MaxValue ? MathF.Min(radius, reach * ReachShare) : radius;
    }

    /// <summary>The unit vector along a bearing in radians.</summary>
    public static Vector2 Direction(float bearing) => new(MathF.Cos(bearing), MathF.Sin(bearing));

    /// <summary>
    /// A wolf's bearing from the target in a pincer: even places take one wing and odd ones the other, each
    /// <see cref="PincerAngle"/> round from <paramref name="axis"/> (the pack's own side), later pairs further behind.
    /// </summary>
    public static float PincerBearing(float axis, int index)
    {
        var side = index % 2 == 0 ? 1f : -1f;
        return axis + side * (PincerAngle + index / 2 * PincerFan);
    }

    /// <summary>The bearing of one of several ships fanned evenly about <paramref name="bearing"/>, <paramref name="step"/> apart.</summary>
    public static float Fan(float bearing, int index, int count, float step)
    {
        return bearing + (index - (count - 1) / 2f) * step;
    }

    /// <summary>
    /// The station of one of several ships abreast: <paramref name="radius"/> out along <paramref name="bearing"/>,
    /// <paramref name="spacing"/> apart across it, the middle of the line on the bearing.
    /// </summary>
    public static Vector2 Abreast(float bearing, float radius, int index, int count, float spacing)
    {
        var along = Direction(bearing);
        var across = new Vector2(-along.Y, along.X);
        return along * radius + across * ((index - (count - 1) / 2f) * spacing);
    }

    /// <summary>A bearing turned towards another by at most <paramref name="step"/>, the short way round.</summary>
    public static float Turn(float current, float wanted, float step)
    {
        var delta = (wanted - current) % MathF.Tau;
        if (delta > MathF.PI)
            delta -= MathF.Tau;
        else if (delta < -MathF.PI)
            delta += MathF.Tau;
        return current + Math.Clamp(delta, -step, step);
    }

    /// <summary>
    /// Where a screening ship holds, from the threat's middle: on the line to the ship it guards,
    /// <see cref="ScreenGap"/> short of it, but never nearer the threat than <see cref="ScreenMin"/> of its ring
    /// unless the two are closer together than that.
    /// </summary>
    public static Vector2 Screen(Vector2 toGuarded, float ring)
    {
        var distance = toGuarded.Length();
        if (distance < 1f)
            return Vector2.Zero;

        var along = MathF.Max(distance - ScreenGap, MathF.Min(ring * ScreenMin, distance * 0.5f));
        return toGuarded / distance * along;
    }

    /// <summary>How many of a pack's wolves go ahead of a running target; one always stays on it.</summary>
    public static int Blockers(int wolves, float share)
    {
        return share <= 0f ? 0 : Math.Clamp((int) MathF.Ceiling(wolves * share), 0, Math.Max(wolves - 1, 0));
    }

    /// <summary>Whether a ship of a pack giving ground is in the half that falls back this turn.</summary>
    public static bool FallsBack(int index, int phase) => (index + phase) % 2 == 0;

    /// <summary>A pack's strength from 0 to 1: how fit its ships are, summed, against the most ships it has had.</summary>
    public static float Strength(float fit, int most) => most <= 0 ? 0f : Math.Clamp(fit / most, 0f, 1f);

    /// <summary>Whether a play has cost its pack more strength than its doctrine bears; <paramref name="loss"/> 0 bears any.</summary>
    public static bool Failing(float best, float now, float loss) => loss > 0f && best - now >= loss;

    /// <summary>
    /// Whether a small pack is outgunned enough to keep its distance: its target's guns against its own, each counted
    /// by how whole its ship is. Once it is, the odds must ease well under <paramref name="mark"/> before it is not.
    /// </summary>
    public static bool Outgunned(float own, float target, float mark, bool already)
    {
        return mark > 0f && target > own * mark * (already ? StandOffEase : 1f);
    }

    /// <summary>How much further than a ship's guns carry something must be, or reach, before it counts as past them.</summary>
    public const float RangeSlack = 1.1f;

    /// <summary>The share of the way into its guns' reach a ship must cover in one trial to count as catching up.</summary>
    public const float GainShare = 0.15f;

    /// <summary>How far past an attacker's reach a ship breaks off to, and the furthest it goes.</summary>
    public const float ClearShare = 1.15f;
    public const float ClearMost = 5000f;

    /// <summary>Whether a distance, or another ship's reach, is past a ship's own guns; never when their <paramref name="reach"/> is unknown (0).</summary>
    public static bool Outranged(float distance, float reach) => reach > 0f && distance > reach * RangeSlack;

    /// <summary>Whether a ship is getting its target into its guns' reach: how far off it was as it began, and is now.</summary>
    public static bool Gaining(float from, float now, float reach) => from - now >= (from - reach) * GainShare;

    /// <summary>How far off a ship breaks off to: past its attacker's reach, or past where it was being hit if that is further.</summary>
    public static float Clear(float reach, float gap) => MathF.Max(MathF.Min(MathF.Max(reach, gap) * ClearShare, ClearMost), gap);

    /// <summary>
    /// Picks one of several weights at <paramref name="roll"/> (0 to 1 of their sum); -1 when none is above 0.
    /// </summary>
    public static int Pick(IReadOnlyList<float> weights, float roll)
    {
        var total = 0f;
        foreach (var weight in weights)
            total += MathF.Max(weight, 0f);
        if (total <= 0f)
            return -1;

        var at = Math.Clamp(roll, 0f, 1f) * total;
        var last = -1;
        for (var i = 0; i < weights.Count; i++)
        {
            if (weights[i] <= 0f)
                continue;
            last = i;
            at -= weights[i];
            if (at < 0f)
                return i;
        }

        return last;
    }

    /// <summary>The hull share under which a ship of a temper falls back, from its doctrine's; 0 never.</summary>
    public static float WithdrawAt(WGTacticTemper temper, float hull)
    {
        return temper switch
        {
            WGTacticTemper.Cautious => hull > 0f ? MathF.Min(hull + CautiousWithdraw, 0.95f) : 0f,
            WGTacticTemper.Aggressive => hull * AggressiveWithdraw,
            WGTacticTemper.Reckless => 0f,
            _ => hull,
        };
    }

    /// <summary>
    /// How far a point inside a box is from the box's edge along a direction: the hull an incoming shot from that
    /// side must pass to reach it. 0 for a point outside.
    /// </summary>
    public static float Depth(Vector2 point, Vector2 direction, Vector2 min, Vector2 max)
    {
        if (point.X < min.X || point.X > max.X || point.Y < min.Y || point.Y > max.Y)
            return 0f;

        var depth = float.MaxValue;
        if (MathF.Abs(direction.X) > 0.0001f)
            depth = MathF.Min(depth, ((direction.X > 0f ? max.X : min.X) - point.X) / direction.X);
        if (MathF.Abs(direction.Y) > 0.0001f)
            depth = MathF.Min(depth, ((direction.Y > 0f ? max.Y : min.Y) - point.Y) / direction.Y);
        return depth < float.MaxValue ? MathF.Max(depth, 0f) : 0f;
    }

    /// <summary>
    /// The side of a hull to show a target, of sides given by guns that bear, hull over the vitals (0 to 1) and hits
    /// already taken there. The side shown now is kept unless another beats it by <see cref="FacingKeep"/>. -1 when
    /// no side is better than another.
    /// </summary>
    public static int Face(IReadOnlyList<int> guns, IReadOnlyList<float> armour, IReadOnlyList<float> wear,
        float gunWeight, float armourWeight, float wearWeight, int current)
    {
        var count = guns.Count;
        var most = 0;
        for (var i = 0; i < count; i++)
            most = Math.Max(most, guns[i]);

        var best = -1;
        var (high, low) = (float.MinValue, float.MaxValue);
        var held = float.MinValue;
        for (var i = 0; i < count; i++)
        {
            var score = (most > 0 ? gunWeight * guns[i] / most : 0f) + armourWeight * armour[i]
                        - wearWeight * MathF.Min(wear[i] / WearFull, 1f);
            low = MathF.Min(low, score);
            if (i == current)
                held = score;
            if (score <= high)
                continue;
            high = score;
            best = i;
        }

        if (high - low < 0.01f)
            return -1;

        return current >= 0 && current < count && high - held < FacingKeep ? current : best;
    }

    /// <summary>
    /// How great a threat an attacker is to a defended hull: the damage it has lately done, a bigger hull counting
    /// for more. A hull of <see cref="LineTiles"/> tiles counts 1 plus <paramref name="size"/> times its damage.
    /// </summary>
    public static float Threat(float damage, int tiles, float size)
    {
        return damage <= 0f ? 0f : damage * (1f + MathF.Max(size, 0f) * MathF.Min(tiles / (float) LineTiles, ThreatSizeCap));
    }

    /// <summary>
    /// Which of several threats defenders go for: the greatest, but the one they are on now is kept unless another is
    /// <see cref="ThreatKeep"/> times as great. -1 when none is above 0.
    /// </summary>
    public static int TopThreat(IReadOnlyList<float> threats, int current)
    {
        var best = -1;
        for (var i = 0; i < threats.Count; i++)
        {
            if (threats[i] > 0f && (best < 0 || threats[i] > threats[best]))
                best = i;
        }

        if (best < 0 || current < 0 || current >= threats.Count || threats[current] <= 0f)
            return best;

        return threats[best] >= threats[current] * ThreatKeep ? best : current;
    }

    /// <summary>The angle from one bearing to another the short way round, from minus half a turn to half a turn.</summary>
    public static float Between(float from, float to)
    {
        var delta = (to - from) % MathF.Tau;
        if (delta > MathF.PI)
            delta -= MathF.Tau;
        else if (delta < -MathF.PI)
            delta += MathF.Tau;
        return delta;
    }

    /// <summary>Whether a bearing lies within <paramref name="arc"/> radians either way of a guard's own post.</summary>
    public static bool InArc(float bearing, float post, float arc) => MathF.Abs(Between(post, bearing)) <= arc;

    /// <summary>
    /// Where one of several guards stands in an attacker's line of fire, from the middle of the hull it defends: on
    /// the line to the attacker at its own ring's <paramref name="radius"/>, or <see cref="GuardShare"/> of the way
    /// to an attacker nearer than that, never under <paramref name="least"/>; several stand abreast across the line.
    /// </summary>
    public static Vector2 Interpose(Vector2 toThreat, float radius, float least, int index, int count, float spacing)
    {
        var distance = toThreat.Length();
        if (distance < 1f)
            return Vector2.Zero;

        var along = MathF.Max(MathF.Min(radius, distance * GuardShare), least);
        return Abreast(MathF.Atan2(toThreat.Y, toThreat.X), along, index, count, spacing);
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
