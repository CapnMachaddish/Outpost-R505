using Content.Shared._WG.BodyRig;

namespace Content.Shared._WG.CharacterSize;

/// <summary>Profile scale limits shared by the editor, preview and server.</summary>
public static class CharacterScale
{
    /// <summary>Neither slider can shrink a sprite below its original minimum.</summary>
    public const float Minimum = 0.8f;

    /// <summary>The largest setting before sizes went past 120%. No art limits a slider below it.</summary>
    public const float Guaranteed = 2.0f; // OUTPOST R505: NAH FUCK YOU, COMMIT BIGULUS

    /// <summary>Limit each measured axis to 64 pixels after scaling, but never below <see cref="Guaranteed"/>.</summary>
    public static float Maximum(int pixels) => Math.Max(Guaranteed, (float) BodyRigRules.MaxCanvas / pixels);

    /// <summary>A wide layer also limits height so the width ratio always has a valid solution.</summary>
    public static float MaxHeight(CharacterFrame frame) => Math.Min(Maximum(frame.Height), Maximum(frame.Width) / Minimum);

    /// <summary>Allow a fifth of the height setting in either direction within the frame limits.</summary>
    public static (float Min, float Max) WidthRange(float height, int widthPixels)
    {
        return (Math.Max(Minimum, height * 0.8f), Math.Min(Maximum(widthPixels), height * 1.2f));
    }

    /// <summary>Enforce the slider limits before the custom body has loaded.</summary>
    public static (float Width, float Height) Clamp(float width, float height)
        => Clamp(width, height, CharacterFrame.Minimum);

    /// <summary>Clamp each axis against the rendered layers.</summary>
    public static (float Width, float Height) Clamp(float width, float height, CharacterFrame frame)
    {
        height = Math.Clamp(ValidOrDefault(height), Minimum, MaxHeight(frame));
        var range = WidthRange(height, frame.Width);
        return (Math.Clamp(ValidOrDefault(width), range.Min, range.Max), height);
    }

    private static float ValidOrDefault(float value) => float.IsFinite(value) && value > 0.005f ? value : 1f;
}
