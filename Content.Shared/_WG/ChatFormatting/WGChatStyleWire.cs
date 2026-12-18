using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The one tag styled words are sent in, <c>[wgstyle="5:ff0000:0000ff,3w"]</c>, with the words whole inside it so
/// filters and codewords still match. Each run is a length, a letter for the rainbow (r), for a motion (s, w or x) and for
/// a voice colour on the radio (v), and a colour or the two colours it blends between. Only the server writes it; one a player types is escaped.
/// </summary>
public static class WGChatStyleWire
{
    public const string TagName = "wgstyle";

    /// <summary>Marks a tag on paper, which is light: colours there aren't lightened for the chat's dark background.</summary>
    public const string PaperAttribute = "paper";

    /// <summary>The end of the tag.</summary>
    public const string Close = "[/" + TagName + "]";

    /// <summary>The most characters a tag's runs cover; more is cut off.</summary>
    private const int MaxLength = 50_000;

    /// <summary>The longest blend tried, which bounds the work of writing a long message.</summary>
    private const int MaxBlend = 128;

    /// <summary>How far a channel may be from the blend it is sent as.</summary>
    private const int Tolerance = 1;

    private const char Rainbow = 'r';
    private const char Shake = 's';
    private const char Wave = 'w';
    private const char Scramble = 'x';
    private const char RadioVoice = 'v';

    // An escaped character is matched first, so a tag a player typed, which is escaped, is never taken for a real one.
    private static readonly Regex Tags = new(@"\\.|\[/?" + TagName + @"[^\]]*\]", RegexOptions.Singleline);

    /// <summary>The start of the tag for words in these styles.</summary>
    public static string Open(IReadOnlyList<WGCharStyle> styles, bool paper = false)
    {
        return $"[{TagName}=\"{Encode(styles)}\"{(paper ? $" {PaperAttribute}=1" : string.Empty)}]";
    }

    /// <summary>The styles as the tag's runs.</summary>
    public static string Encode(IReadOnlyList<WGCharStyle> styles)
    {
        var runs = new StringBuilder();
        for (var start = 0; start < styles.Count;)
        {
            var style = styles[start];
            var flat = 1;
            while (start + flat < styles.Count && styles[start + flat] == style)
            {
                flat++;
            }

            var blend = BlendLength(styles, start);
            var length = Math.Max(flat, blend);
            if (runs.Length > 0)
                runs.Append(',');

            runs.Append(length.ToString(CultureInfo.InvariantCulture));
            if (style.Rainbow)
                runs.Append(Rainbow);

            switch (style.Motion)
            {
                case WGMotion.Shake:
                    runs.Append(Shake);
                    break;
                case WGMotion.Wave:
                    runs.Append(Wave);
                    break;
                case WGMotion.Scramble:
                    runs.Append(Scramble);
                    break;
            }

            if (style.RadioVoice)
                runs.Append(RadioVoice);

            if (style.HasColor)
            {
                runs.Append(':').Append(style.Color.ToString("x6", CultureInfo.InvariantCulture));
                if (blend > flat)
                    runs.Append(':').Append(styles[start + length - 1].Color.ToString("x6", CultureInfo.InvariantCulture));
            }

            start += length;
        }

        return runs.ToString();
    }

    /// <summary>The style of every character the runs cover; what can't be read ends them.</summary>
    public static WGCharStyle[] Decode(string runs)
    {
        var styles = new List<WGCharStyle>();
        foreach (var run in runs.Split(','))
        {
            var parts = run.Split(':');
            var digits = 0;
            while (digits < parts[0].Length && char.IsAsciiDigit(parts[0][digits]))
            {
                digits++;
            }

            if (!int.TryParse(parts[0].Substring(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                || parts.Length > 3
                || length > MaxLength - styles.Count
                || !TryReadLetters(parts[0], digits, out var style))
                break;

            var from = 0;
            if (parts.Length > 1 && !TryReadColor(parts[1], out from))
                break;

            var to = from;
            if (parts.Length > 2 && !TryReadColor(parts[2], out to))
                break;

            for (var i = 0; i < length; i++)
            {
                var colored = parts.Length == 1 ? style : style.WithColor(from == to ? from : Step(from, to, i, length));
                styles.Add(style.RadioVoice ? colored.WithRadioVoice() : colored);
            }
        }

        return styles.ToArray();
    }

    /// <summary><paramref name="markup"/> without its style tags; the words inside them stay.</summary>
    public static string Strip(string markup)
    {
        return markup.Contains(TagName)
            ? Tags.Replace(markup, match => match.Value[0] == '\\' ? match.Value : string.Empty)
            : markup;
    }

    private static bool TryReadLetters(string run, int start, out WGCharStyle style)
    {
        style = default;
        for (var i = start; i < run.Length; i++)
        {
            switch (run[i])
            {
                case Rainbow:
                    style = style.WithRainbow();
                    break;
                case Shake:
                    style = style.WithMotion(WGMotion.Shake);
                    break;
                case Wave:
                    style = style.WithMotion(WGMotion.Wave);
                    break;
                case Scramble:
                    style = style.WithMotion(WGMotion.Scramble);
                    break;
                case RadioVoice:
                    style = style.WithRadioVoice();
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    /// <summary>How many characters from <paramref name="start"/> one even blend covers.</summary>
    private static int BlendLength(IReadOnlyList<WGCharStyle> styles, int start)
    {
        var length = 1;
        if (!styles[start].HasColor)
            return length;

        while (length < MaxBlend && start + length < styles.Count
               && styles[start + length].HasColor
               && styles[start + length].Motion == styles[start].Motion
               && styles[start + length].RadioVoice == styles[start].RadioVoice
               && IsBlend(styles, start, length + 1))
        {
            length++;
        }

        return length;
    }

    private static bool IsBlend(IReadOnlyList<WGCharStyle> styles, int start, int length)
    {
        var from = styles[start].Color;
        var to = styles[start + length - 1].Color;
        for (var i = 1; i < length - 1; i++)
        {
            var sent = Step(from, to, i, length);
            var actual = styles[start + i].Color;
            for (var shift = 0; shift <= 16; shift += 8)
            {
                if (Math.Abs((sent >> shift & 0xFF) - (actual >> shift & 0xFF)) > Tolerance)
                    return false;
            }
        }

        return true;
    }

    private static int Step(int from, int to, int index, int length)
    {
        return length <= 1 ? from : WGChatStyle.Mix(from, to, (float) index / (length - 1));
    }

    private static bool TryReadColor(string hex, out int color)
    {
        color = 0;
        return hex.Length == 6
               && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color);
    }
}
