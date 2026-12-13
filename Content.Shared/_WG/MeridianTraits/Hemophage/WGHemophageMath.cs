using Robust.Shared.Serialization;

namespace Content.Shared._WG.MeridianTraits.Hemophage;

/// <summary>How hungry a hemophage is, by the blood in its pool.</summary>
[Serializable, NetSerializable]
public enum WGHemophageHunger : byte
{
    Sated,
    Fed,
    Hungry,
    Starving,
}

/// <summary>The hemophage's hunger arithmetic, kept pure so it can be tested without a server.</summary>
public static class WGHemophageMath
{
    /// <summary>
    /// Piecewise-linear interpolation of <paramref name="x"/> through the points (<paramref name="xs"/>,
    /// <paramref name="ys"/>), held flat past either end. <paramref name="xs"/> must rise.
    /// </summary>
    public static float Interpolate(float x, IReadOnlyList<float> xs, IReadOnlyList<float> ys)
    {
        var count = Math.Min(xs.Count, ys.Count);
        if (count == 0)
            return 0f;

        if (x <= xs[0])
            return ys[0];

        for (var i = 1; i < count; i++)
        {
            if (x > xs[i])
                continue;

            var span = xs[i] - xs[i - 1];
            if (span <= 0f)
                return ys[i];

            var t = (x - xs[i - 1]) / span;
            return ys[i - 1] + (ys[i] - ys[i - 1]) * t;
        }

        return ys[count - 1];
    }

    /// <summary>The hunger stage of a pool holding <paramref name="ratio"/> of a normal bloodstream.</summary>
    public static WGHemophageHunger Stage(float ratio, float satedRatio, float fedRatio, float hungryRatio)
    {
        if (ratio >= satedRatio)
            return WGHemophageHunger.Sated;
        if (ratio >= fedRatio)
            return WGHemophageHunger.Fed;
        if (ratio >= hungryRatio)
            return WGHemophageHunger.Hungry;
        return WGHemophageHunger.Starving;
    }

    /// <summary>
    /// The blood gauge's severity, 0 to 10, laid over the stages: 0 at the death line, 4 where starving starts, 6 where
    /// fed starts, 9 where sated starts and 10 at a full pool.
    /// </summary>
    public static short GaugeSeverity(float ratio, float deathRatio, float hungryRatio, float fedRatio, float satedRatio, float maxRatio)
    {
        var level = Interpolate(ratio,
            new[] { deathRatio, hungryRatio, fedRatio, satedRatio, maxRatio },
            new[] { 0f, 4f, 6f, 9f, 10f });
        return (short) Math.Clamp(MathF.Round(level), 0, 10);
    }
}
