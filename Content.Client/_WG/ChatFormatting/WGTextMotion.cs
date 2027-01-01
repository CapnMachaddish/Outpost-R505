using System.Numerics;
using System.Text;
using Content.Shared._WG.ChatFormatting;

namespace Content.Client._WG.ChatFormatting;

/// <summary>Where moving letters sit and what they show at a moment, shared by styled chat and NanoChat's effects.</summary>
public static class WGTextMotion
{
    private const string Lower = "abcdefghijklmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>How many times a second a scrambled letter may change.</summary>
    private const float ScrambleRate = 8f;

    /// <summary>The noise above which a letter is scrambled, which leaves about one in ten so at a time.</summary>
    private const float ScrambleAbove = 0.8f;

    /// <summary>How far a letter sits from its place at a time, in virtual pixels.</summary>
    public static Vector2 Offset(WGMotion motion, int index, float time)
    {
        switch (motion)
        {
            case WGMotion.Shake:
                var step = (int) (time * 20);
                return new Vector2(Noise(step * 7919 + index * 31), Noise(step * 104729 + index * 17)) * 1.5f;
            case WGMotion.Wave:
                return new Vector2(0, MathF.Sin(time * 5f - index * 0.5f) * 2.5f);
            default:
                return Vector2.Zero;
        }
    }

    /// <summary>The colour of a letter in a drifting rainbow at a time.</summary>
    public static Color Rainbow(int index, float time)
    {
        return WGChatStyle.RainbowAt(index, time * 0.25f % 1f);
    }

    /// <summary>The letter a scrambled one shows at a time: mostly itself, and now and then another.</summary>
    public static Rune Scramble(Rune letter, int index, float time)
    {
        if (!Rune.IsLetter(letter))
            return letter;

        var seed = (int) (time * ScrambleRate) * 6151 + index * 97;
        if (Noise(seed) < ScrambleAbove)
            return letter;

        var pick = (int) ((Noise(seed + 49157) + 1f) / 2f * Lower.Length);
        return new Rune((Rune.IsUpper(letter) ? Upper : Lower)[Math.Clamp(pick, 0, Lower.Length - 1)]);
    }

    /// <summary>A repeatable value from -1 to 1 for an integer.</summary>
    private static float Noise(int n)
    {
        n = (n << 13) ^ n;
        var hashed = (n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff;
        return 1f - hashed / 1073741824f;
    }
}
