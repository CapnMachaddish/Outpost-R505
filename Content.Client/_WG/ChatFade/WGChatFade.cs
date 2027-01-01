using Content.Client._WG.ChatPortraits;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatFade;

/// <summary>The timing and the arithmetic of the chat window's fade, kept apart from the controls so it can be tested.</summary>
public static class WGChatFade
{
    /// <summary>How long the cursor has to be away before the window starts to fade, in seconds.</summary>
    public const float Delay = 0.6f;

    /// <summary>How long fading out takes, and coming back, in seconds.</summary>
    public const float OutTime = 0.5f;
    public const float InTime = 0.12f;

    /// <summary>How solid the tabs, the input line and the unmatched lines stay when the whole window is faded.</summary>
    public const float FadedWindow = 0.15f;

    /// <summary>The newest lines of the log that are faded: more than a chat window shows at once.</summary>
    public const int Tail = 150;

    /// <summary>
    /// The least change in the text's alpha worth laying lines out again for. A line's colour is part of its layout,
    /// so the text follows the fade in steps this small; the rest of the window follows it every frame.
    /// </summary>
    public const float TextStep = 0.02f;

    /// <summary>The shortest a line of the log can be, in UI pixels; small text sets the floor.</summary>
    public const float ShortestLine = 10;

    /// <summary>
    /// The attribute a faded line's colour tags carry, holding the colour from before the fade. Every step is worked
    /// out from it, so a line can go any way any number of times and come back exactly.
    /// </summary>
    public const string OriginalAttribute = "wgfade";

    /// <summary>
    /// The fade a frame later: 0 is fully shown and 1 fully faded. It rises once the cursor has been
    /// <paramref name="away"/> for <see cref="Delay"/>, and falls, faster, as soon as it is back.
    /// </summary>
    public static float Step(float progress, bool away, float awayFor, float deltaSeconds)
    {
        if (!away)
            return MathF.Max(0, progress - deltaSeconds / InTime);

        return awayFor < Delay ? progress : MathF.Min(1, progress + deltaSeconds / OutTime);
    }

    /// <summary>Eased at both ends, so the fade out starts and settles gently.</summary>
    public static float Ease(float progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        return p * p * (3 - 2 * p);
    }

    /// <summary>Fast at first and gentle at the end, so the window answers the cursor at once.</summary>
    public static float EaseOut(float progress)
    {
        var p = 1 - Math.Clamp(progress, 0, 1);
        return 1 - p * p;
    }

    /// <summary>
    /// The fade as it is shown, 0 fully shown and 1 fully faded, at <paramref name="progress"/>. Fading out it eases at
    /// both ends; coming back it eases out. Each leg starts from where the last one turned, at
    /// <paramref name="fromProgress"/> showing <paramref name="fromShown"/>, so turning mid-fade doesn't jump.
    /// </summary>
    public static float Shown(float progress, bool fadingOut, float fromProgress, float fromShown)
    {
        if (fadingOut)
        {
            if (fromProgress >= 1)
                return 1;

            return fromShown + (1 - fromShown) * Ease((progress - fromProgress) / (1 - fromProgress));
        }

        if (fromProgress <= 0)
            return 0;

        return fromShown * (1 - EaseOut((fromProgress - progress) / fromProgress));
    }

    /// <summary>The background's opacity at a point of the fade, from the player's own setting down to nothing.</summary>
    public static float Background(float opacity, float progress)
    {
        return opacity * (1 - Math.Clamp(progress, 0, 1));
    }

    /// <summary>How solid the tabs, the input line and the unmatched lines are at a point of the fade.</summary>
    public static float Window(float progress)
    {
        return 1 + (FadedWindow - 1) * Math.Clamp(progress, 0, 1);
    }

    /// <summary>The most lines of a log <paramref name="height"/> tall that can be on show at once.</summary>
    public static int VisibleLines(float height)
    {
        return Math.Clamp((int) MathF.Ceiling(height / ShortestLine) + 1, 1, Tail);
    }

    /// <summary>Whether a chat line carries a fade.</summary>
    public static bool IsFaded(FormattedMessage message)
    {
        foreach (var node in message.Nodes)
        {
            if (node.Name == "color" && node.Attributes.ContainsKey(OriginalAttribute))
                return true;
        }

        return false;
    }

    /// <summary>
    /// A copy of a chat line with every colour in it <paramref name="alpha"/> times as solid as before any fade. At 1
    /// the line comes back as it was, without the fade's attribute.
    /// </summary>
    public static FormattedMessage Scale(FormattedMessage message, float alpha)
    {
        var restore = alpha >= 1;
        var scaled = new FormattedMessage(message.Count);
        foreach (var node in message.Nodes)
        {
            if (node.Name == WGChatPortraitTag.TagName && !node.Closing)
            {
                scaled.PushTag(WGChatPortraitTag.Fade(node, alpha));
                continue;
            }

            if (node.Name != "color" || node.Closing || !node.Value.TryGetColor(out var shown))
            {
                scaled.PushTag(node);
                continue;
            }

            var original = node.Attributes.TryGetValue(OriginalAttribute, out var kept) && kept.TryGetColor(out var keptColor)
                ? keptColor.Value
                : shown.Value;

            var attributes = new Dictionary<string, MarkupParameter>(node.Attributes);
            attributes.Remove(OriginalAttribute);
            if (!restore)
                attributes[OriginalAttribute] = new MarkupParameter(original);

            var color = restore ? original : original.WithAlpha(Math.Clamp(original.A * alpha, 0, 1));
            scaled.PushTag(new MarkupNode("color", new MarkupParameter(color), attributes));
        }

        return scaled;
    }
}
