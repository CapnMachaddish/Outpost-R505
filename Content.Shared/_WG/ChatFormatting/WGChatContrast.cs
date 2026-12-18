namespace Content.Shared._WG.ChatFormatting;

/// <summary>Lightens colours that are too close to the chat's dark background to read.</summary>
public static class WGChatContrast
{
    /// <summary>The contrast text needs, by the WCAG's measure.</summary>
    public const float Readable = 4.5f;

    /// <summary>The contrast the brightness setting asks for at its highest.</summary>
    public const float Strongest = 7f;

    /// <summary>The contrast a brightness setting from 0 to 1 asks for; 0 asks for none, which leaves colours as picked.</summary>
    public static float RatioFor(float strength)
    {
        return 1f + Math.Clamp(strength, 0f, 1f) * (Strongest - 1f);
    }

    /// <summary>
    /// <paramref name="color"/> (<c>0xRRGGBB</c>), made just bright enough to stand out from <paramref name="background"/>;
    /// unchanged when it already does, or when <paramref name="ratio"/> asks for nothing. It is turned up in its own hue
    /// first, so a dark red becomes a stronger red and not pink, and is only mixed with white when that isn't enough.
    /// </summary>
    public static int Brighten(int color, int background, float ratio = Readable)
    {
        var target = (Luminance(background) + 0.05f) * ratio - 0.05f;
        if (ratio <= 1f || Luminance(color) >= target)
            return color;

        var pure = Purest(color);
        return Luminance(pure) >= target ? Towards(color, pure, target) : Towards(pure, 0xFFFFFF, target);
    }

    /// <summary>The colour at its brightest in the same hue and saturation; black has none and stays black.</summary>
    private static int Purest(int color)
    {
        var most = Math.Max(color >> 16 & 0xFF, Math.Max(color >> 8 & 0xFF, color & 0xFF));
        return most == 0 ? color : Channel(16) << 16 | Channel(8) << 8 | Channel(0);

        int Channel(int shift)
        {
            return (int) MathF.Round((color >> shift & 0xFF) * 255f / most);
        }
    }

    /// <summary>The first colour on the way from one to a brighter one that is bright enough.</summary>
    private static int Towards(int from, int to, float target)
    {
        var low = 0f;
        var high = 1f;
        for (var i = 0; i < 10; i++)
        {
            var middle = (low + high) / 2f;
            if (Luminance(WGChatStyle.Mix(from, to, middle)) < target)
                low = middle;
            else
                high = middle;
        }

        return WGChatStyle.Mix(from, to, high);
    }

    /// <summary>The contrast between two colours, from 1 for the same to 21 for black on white.</summary>
    public static float Ratio(int a, int b)
    {
        var first = Luminance(a) + 0.05f;
        var second = Luminance(b) + 0.05f;
        return Math.Max(first, second) / Math.Min(first, second);
    }

    private static float Luminance(int color)
    {
        return 0.2126f * Linear(color >> 16 & 0xFF) + 0.7152f * Linear(color >> 8 & 0xFF) + 0.0722f * Linear(color & 0xFF);
    }

    private static float Linear(int channel)
    {
        var value = channel / 255f;
        return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }
}
