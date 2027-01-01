using System.Numerics;
using Content.Shared._WG.Intimacy;
using Robust.Client.Graphics;

namespace Content.Client._WG.Intimacy;

/// <summary>Draws Lull's popups: letters that lag, droop and double, more so the limper the reader is.</summary>
public static class LullPopup
{
    public static void Draw(DrawingHandleScreen handle, Font font, Vector2 position, string text, float scale, float time, float alpha, bool still)
    {
        var limp = IoCManager.Resolve<IEntityManager>().System<LullOverlaySystem>().Strength;
        var length = Math.Max(1, text.Length);
        // The words come apart a little.
        var gap = limp * 2f * scale;
        position -= (handle.GetDimensions(font, text, scale) + new Vector2(gap * length, 0f)) / 2f;
        var index = 0;
        foreach (var letter in text.EnumerateRunes())
        {
            var along = (float) index / length;
            var glyph = letter.ToString();
            var place = position;
            var shown = alpha;
            var blur = limp * 1.5f * scale;
            if (!still)
            {
                // Each letter comes a moment after the last, slower the limper they are, and sinks as it stays.
                var age = time - along * (0.5f + limp);
                if (age <= 0f)
                    break;

                shown *= Math.Clamp(age / 0.5f, 0f, 1f);
                place.Y += (MathF.Sin(time * 1.1f - index * 0.22f) * (1f + limp) + limp * along * Math.Min(age, 5f) * 1.8f) * scale;
                blur *= 1f + 0.6f * MathF.Sin(time * 1.6f + index * 0.1f);
            }

            var color = LullText.At(along);
            handle.DrawString(font, place + new Vector2(scale), glyph, scale, Color.FromHex("#1b1226").WithAlpha(shown * 0.8f));
            if (limp > 0.05f)
            {
                handle.DrawString(font, place + new Vector2(blur, 0f), glyph, scale, color.WithAlpha(shown * 0.35f));
                handle.DrawString(font, place - new Vector2(blur, 0f), glyph, scale, color.WithAlpha(shown * 0.35f));
            }

            var size = handle.DrawString(font, place, glyph, scale, color.WithAlpha(shown));
            position.X += size.X + gap;
            index++;
        }
    }
}
