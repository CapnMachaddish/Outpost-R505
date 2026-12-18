using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Contracts;

/// <summary>
/// The word "Coda" wherever the board writes it: one of its letters lost to noise, flickering to new ones, and split in red
/// and cyan where the text is drawn, as the chart writes the Coda's own name. Held still under reduced motion.
/// </summary>
public static class WGContractCoda
{
    private static readonly Regex Word = new(@"\bcoda\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Noise = "#$%@!&*?~^";

    /// <summary>Seconds each garbling holds before it flickers to another, as on the chart.</summary>
    private const float Seconds = 0.6f;

    public static readonly Color Red = Color.FromHex("#ff3c5a");
    public static readonly Color Cyan = Color.FromHex("#5ac8ff");

    public static bool In(string text) => text.Contains("coda", StringComparison.OrdinalIgnoreCase) && Word.IsMatch(text);

    /// <summary>Which garbling shows now; always the first under reduced motion.</summary>
    public static int Flicker()
    {
        if (IoCManager.Resolve<IConfigurationManager>().GetCVar(CCVars.ReducedMotion))
            return 0;

        return (int) (IoCManager.Resolve<IGameTiming>().RealTime.TotalSeconds / Seconds);
    }

    /// <summary>One mention with one of its letters swapped for noise, picked by the seed, so the word still reads.</summary>
    private static string Garble(string word, int seed)
    {
        var state = (uint) seed * 2654435761u + 1u;
        var chars = word.ToCharArray();
        state = state * 1664525u + 1013904223u;
        var at = (int) ((state >> 8) % (uint) chars.Length);
        state = state * 1664525u + 1013904223u;
        chars[at] = Noise[(int) ((state >> 4) % (uint) Noise.Length)];
        return new string(chars);
    }

    private static int Seed(int index, int flicker) => index * 31 + flicker * 7919;

    /// <summary>The text with each mention garbled, for a plain label.</summary>
    public static string Plain(string text, int flicker)
    {
        return Word.Replace(text, m => Garble(m.Value, Seed(m.Index, flicker)));
    }

    /// <summary>
    /// Escaped markup with each mention garbled in the Coda's colour, its lost letters in red and cyan by turns.
    /// Escaping leaves letters alone, so the mentions are found in the escaped text.
    /// </summary>
    public static string Markup(string escaped, int flicker)
    {
        return Word.Replace(escaped, m =>
        {
            var garbled = Garble(m.Value, Seed(m.Index, flicker));
            var builder = new StringBuilder($"[color={WGContractTheme.Coda.ToHex()}]");
            var turn = 0;
            for (var i = 0; i < garbled.Length; i++)
            {
                if (garbled[i] == m.Value[i])
                {
                    builder.Append(garbled[i]);
                    continue;
                }

                builder.Append($"[color={(turn++ % 2 == 0 ? Red : Cyan).ToHex()}]{FormattedMessage.EscapeText(garbled[i].ToString())}[/color]");
            }

            return builder.Append("[/color]").ToString();
        });
    }

    /// <summary>The text in runs, each a mention of the Coda (garbled) or not.</summary>
    public static List<(string Text, bool Coda)> Runs(string text, int flicker)
    {
        var runs = new List<(string, bool)>();
        var last = 0;
        foreach (Match m in Word.Matches(text))
        {
            if (m.Index > last)
                runs.Add((text[last..m.Index], false));
            runs.Add((Garble(m.Value, Seed(m.Index, flicker)), true));
            last = m.Index + m.Length;
        }

        if (last < text.Length)
            runs.Add((text[last..], false));
        return runs;
    }

    /// <summary>
    /// Draws spaced text with each mention of the Coda garbled; <paramref name="split"/> adds the red and cyan copies and
    /// the Coda's colour, which shadow and glow passes leave out.
    /// </summary>
    public static float DrawSpaced(DrawingHandleScreen handle, Font font, Vector2 topLeft, string text, Color color, float scale,
        float spacing, bool split)
    {
        var x = 0f;
        foreach (var (run, coda) in Runs(text, Flicker()))
        {
            var at = topLeft + new Vector2(x, 0f);
            if (coda && split)
            {
                var shift = new Vector2(MathF.Max(1f, 1.5f * scale), 0f);
                WGContractTheme.DrawSpacedRaw(handle, font, at + shift, run, Red.WithAlpha(0.6f * color.A), scale, spacing);
                WGContractTheme.DrawSpacedRaw(handle, font, at - shift, run, Cyan.WithAlpha(0.45f * color.A), scale, spacing);
                x += WGContractTheme.DrawSpacedRaw(handle, font, at, run, WGContractTheme.Coda.WithAlpha(color.A), scale, spacing);
                continue;
            }

            x += WGContractTheme.DrawSpacedRaw(handle, font, at, run, color, scale, spacing);
        }

        return x;
    }
}

/// <summary>A label whose mentions of the Coda garble and flicker.</summary>
public sealed class WGContractCodaLabel : Label
{
    private readonly string _source;
    private int _shown = -1;

    public WGContractCodaLabel(string text)
    {
        _source = text;
        Refresh();
    }

    private void Refresh()
    {
        var flicker = WGContractCoda.Flicker();
        if (flicker == _shown)
            return;

        _shown = flicker;
        Text = WGContractCoda.Plain(_source, flicker);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh();
    }
}

/// <summary>Wrapped text whose mentions of the Coda garble, flicker and take the Coda's colours.</summary>
public sealed class WGContractCodaText : RichTextLabel
{
    private readonly string _before;
    private readonly string _escaped;
    private readonly string _after;
    private readonly Color _color;
    private int _shown = -1;

    /// <summary>Markup text (escaped plain text or a briefing's own markup), the markup around it such as a font tag, and its colour.</summary>
    public WGContractCodaText(string before, string escaped, string after, Color color)
    {
        _before = before;
        _escaped = escaped;
        _after = after;
        _color = color;
        Refresh();
    }

    private void Refresh()
    {
        var flicker = WGContractCoda.Flicker();
        if (flicker == _shown)
            return;

        _shown = flicker;
        SetMessage(FormattedMessage.FromMarkupPermissive(_before + WGContractCoda.Markup(_escaped, flicker) + _after),
            WGContractTheme.Tags, _color);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh();
    }
}
