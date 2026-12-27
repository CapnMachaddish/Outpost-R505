using System.Numerics;
using Content.Shared._WG.Intimacy;
using Robust.Client.Graphics;

namespace Content.Client._WG.Intimacy;

/// <summary>Draws the popups of a trance: letters that sway and drift between violet and pink.</summary>
public static class TrancePopup
{
    /// <summary>They stay longer than other popups, as they are there to be read.</summary>
    public static float Lifetime(string text) => Math.Clamp(text.Length * 0.09f, 3.5f, 7f);

    public static void Draw(DrawingHandleScreen handle, Font font, Vector2 position, string text, float scale, float time, float alpha, bool still)
    {
        if (still)
            time = 0f;

        // Fades in rather than popping up.
        alpha *= still ? 1f : Math.Clamp(time / 0.4f, 0f, 1f);
        position -= handle.GetDimensions(font, text, scale) / 2f;
        var index = 0;
        foreach (var letter in text.EnumerateRunes())
        {
            var sway = still ? 0f : MathF.Sin(time * 2.4f - index * 0.35f) * 2.5f * scale;
            var place = position + new Vector2(0f, sway);
            var glyph = letter.ToString();
            handle.DrawString(font, place + new Vector2(scale), glyph, scale, Color.FromHex("#1f1130").WithAlpha(alpha * 0.8f));
            var size = handle.DrawString(font, place, glyph, scale, TranceText.At(index / 26f - time * 0.22f).WithAlpha(alpha));
            position.X += size.X;
            index++;
        }
    }
}
