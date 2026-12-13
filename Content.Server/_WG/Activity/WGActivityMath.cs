namespace Content.Server._WG.Activity;

/// <summary>The arithmetic of <see cref="WGActivitySystem"/>: samples, bursts and smoothing, all kept to 0..1.</summary>
public static class WGActivityMath
{
    /// <summary>Clamps to 0..1, with NaN read as 0.</summary>
    public static float Clamp01(float value)
    {
        return float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
    }

    /// <summary>
    /// Moves <paramref name="level"/> toward <paramref name="sample"/> by an exponential moving average whose time
    /// constant is <paramref name="smoothSeconds"/>, over <paramref name="seconds"/> of elapsed time. Steps of any
    /// size compose: twenty one-second steps land where one twenty-second step does. No time leaves the level as it
    /// is; no smoothing jumps straight to the sample.
    /// </summary>
    public static float Smooth(float level, float sample, float seconds, float smoothSeconds)
    {
        level = Clamp01(level);
        sample = Clamp01(sample);
        if (!(seconds > 0f))
            return level;

        if (!(smoothSeconds > 0f))
            return sample;

        var alpha = 1f - MathF.Exp(-seconds / smoothSeconds);
        return Clamp01(level + (sample - level) * alpha);
    }

    /// <summary>Adds a burst to a value; a burst that is not positive adds nothing.</summary>
    public static float AddPulse(float value, float amount)
    {
        return amount > 0f ? Clamp01(value + amount) : Clamp01(value);
    }

    /// <summary>
    /// The sample for a body on its feet: <paramref name="still"/> when no direction is held, else the walk or sprint
    /// value, scaled by <paramref name="weightlessFactor"/> without gravity and never under standing still.
    /// </summary>
    public static float Movement(bool moving, bool sprinting, bool weightless,
        float still, float walk, float sprint, float weightlessFactor)
    {
        still = Clamp01(still);
        if (!moving)
            return still;

        var value = Clamp01(sprinting ? sprint : walk);
        if (weightless)
            value *= Clamp01(weightlessFactor);

        return Math.Max(value, still);
    }
}
