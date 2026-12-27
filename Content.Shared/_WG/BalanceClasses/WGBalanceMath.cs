using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BalanceClasses;

/// <summary>Turns measured seconds into a strength and a class.</summary>
public static class WGBalanceMath
{
    /// <summary>The class of an item too weak to be a weapon.</summary>
    public const int NotAWeapon = 0;

    /// <summary>How many situations an item is judged by: the ones it does best in.</summary>
    public const int BestSituations = 2;

    /// <summary>How strong an item is in one situation: the seconds that count as 1 over the seconds it took.</summary>
    public static float Strength(float reference, float seconds)
    {
        return seconds > 0f ? reference / seconds : 0f;
    }

    /// <summary>The seconds a group judges by: with knockouts, or by injury alone.</summary>
    public static Dictionary<ProtoId<WGBalanceSituationPrototype>, float> Counted(
        WGBalanceGroupPrototype group,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> seconds,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> injurySeconds)
    {
        var counted = new Dictionary<ProtoId<WGBalanceSituationPrototype>, float>();
        foreach (var (situation, any) in seconds)
        {
            counted[situation] = !group.KnockoutsCount && injurySeconds.TryGetValue(situation, out var injury) ? injury : any;
        }

        return counted;
    }

    /// <summary>Whether an item does best, knockouts counted, in a situation that it wins by one.</summary>
    public static bool Stuns(
        WGBalanceGroupPrototype group,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> seconds,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> injurySeconds)
    {
        return Strength(group, seconds).BestAt is { } best && injurySeconds.ContainsKey(best);
    }

    /// <summary>An item's strength, the mean of its best situations, and the one it is best at.</summary>
    public static (float Strength, ProtoId<WGBalanceSituationPrototype>? BestAt) Strength(
        WGBalanceGroupPrototype group,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> seconds)
    {
        var found = new List<(float Strength, ProtoId<WGBalanceSituationPrototype> Situation)>();
        foreach (var (situation, reference) in group.Situations)
        {
            if (seconds.TryGetValue(situation, out var took))
                found.Add((Strength(reference, took), situation));
        }

        if (found.Count == 0)
            return (0f, null);

        found.Sort((a, b) => b.Strength.CompareTo(a.Strength));
        var counted = Math.Min(BestSituations, found.Count);
        var total = 0f;
        for (var i = 0; i < counted; i++)
        {
            total += found[i].Strength;
        }

        return (total / counted, found[0].Situation);
    }

    /// <summary>
    /// The class for a strength. An item keeps the class it had until it is past that class's edge by the group's
    /// hysteresis, so one on an edge doesn't flip with every run.
    /// </summary>
    public static int Class(WGBalanceGroupPrototype group, float strength, int? previous = null)
    {
        var plain = NotAWeapon;
        for (var i = 0; i <= group.Bands.Count && strength >= LowerEdge(group, i + 1); i++)
        {
            plain = i + 1;
        }

        if (previous is not { } old || old == plain || old < NotAWeapon || old > group.Bands.Count + 1)
            return plain;

        if (plain > old)
            return strength >= LowerEdge(group, old + 1) * (1f + group.Hysteresis) ? plain : old;

        return strength < LowerEdge(group, old) * (1f - group.Hysteresis) ? plain : old;
    }

    /// <summary>The strength at which a class begins.</summary>
    public static float LowerEdge(WGBalanceGroupPrototype group, int balanceClass)
    {
        return balanceClass switch
        {
            <= NotAWeapon => 0f,
            1 => group.Floor,
            _ => group.Bands[balanceClass - 2],
        };
    }

    /// <summary>Strength after labels and traits, which together move an item by no more than the group allows.</summary>
    /// <param name="group">The item's group.</param>
    /// <param name="strength">The measured strength.</param>
    /// <param name="classes">What labels and traits add up to, in classes.</param>
    public static float Adjust(WGBalanceGroupPrototype group, float strength, float classes)
    {
        if (group.Bands.Count == 0 || group.Floor <= 0f)
            return strength;

        var width = MathF.Pow(group.Bands[^1] / group.Floor, 1f / group.Bands.Count);
        return strength * MathF.Pow(width, Math.Clamp(classes, -group.MaxAdjustment, group.MaxAdjustment));
    }

    /// <summary>Whether one item is slower than another in every situation of its group.</summary>
    public static bool Outclassed(
        WGBalanceGroupPrototype group,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> item,
        IReadOnlyDictionary<ProtoId<WGBalanceSituationPrototype>, float> other)
    {
        foreach (var situation in group.Situations.Keys)
        {
            if (!item.TryGetValue(situation, out var mine) || !other.TryGetValue(situation, out var theirs) || mine <= theirs)
                return false;
        }

        return group.Situations.Count > 0;
    }
}
