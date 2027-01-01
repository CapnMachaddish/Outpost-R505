namespace Content.Shared._WG.ChatInput;

/// <summary>
/// The flash a text box gives when its message is refused: a red tint that fades while the box shakes from side to
/// side and settles. Pure maths, so the box and the composer animate alike.
/// </summary>
public static class WGChatFlash
{
    /// <summary>How long the flash lasts, in seconds.</summary>
    public const float Duration = 0.4f;

    /// <summary>The furthest the box moves to either side, in pixels.</summary>
    public const float Amplitude = 4f;

    /// <summary>How many times the box swings there and back before it settles.</summary>
    private const float Swings = 3f;

    /// <summary>How strong the tint is <paramref name="elapsed"/> seconds in: 1 at the start, 0 once it is over.</summary>
    public static float Strength(float elapsed)
    {
        return elapsed < 0 || elapsed >= Duration ? 0 : 1 - elapsed / Duration;
    }

    /// <summary>How far to the right the box sits <paramref name="elapsed"/> seconds in; negative is to the left.</summary>
    public static float Offset(float elapsed)
    {
        return Strength(elapsed) * Amplitude * MathF.Sin(elapsed / Duration * Swings * 2 * MathF.PI);
    }
}
