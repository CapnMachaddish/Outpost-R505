using System.Globalization;

namespace Content.Shared._WG.CharacterSize;

/// <summary>
/// The density setting of the creator: how heavy a body is for its size. Its range stays inside a quarter of the
/// body's mass, the step the size sliders already give without changing the circle a body is hit in.
/// </summary>
public static class WGBodyDensity
{
    public const float Minimum = 0.8f;
    public const float Maximum = 1.2f;

    /// <summary>Marks the entry in a profile's stored markings. It has no '@', so a build without it skips the entry.</summary>
    private const string Prefix = "wg-density:";

    /// <summary>A density in whole percent within the limits; anything that isn't a number is ordinary.</summary>
    public static float Validate(float density)
    {
        return float.IsFinite(density) ? Math.Clamp(MathF.Round(density * 100f), Minimum * 100f, Maximum * 100f) / 100f : 1f;
    }

    /// <summary>The entry kept with a profile's markings, or null for an ordinary body.</summary>
    public static string? ToStored(float density)
    {
        var percent = (int) MathF.Round(Validate(density) * 100f);
        return percent == 100 ? null : $"{Prefix}{percent.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The density among a profile's stored markings.</summary>
    public static float FromStored(IEnumerable<string>? markings)
    {
        if (markings == null)
            return 1f;

        foreach (var entry in markings)
        {
            if (entry.StartsWith(Prefix, StringComparison.Ordinal)
                && int.TryParse(entry[Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var percent))
                return Validate(percent / 100f);
        }

        return 1f;
    }
}
