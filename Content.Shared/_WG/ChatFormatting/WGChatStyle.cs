using System.Linq;
using System.Numerics;
using System.Text;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The style tags a player can type into chat: <c>[color=red]</c>, <c>[gradient=#f00,#00f]</c>, <c>[rainbow]</c>,
/// <c>[shake]</c>, <c>[wave]</c> and <c>[scramble]</c>. They come off the message here and turn into a style per
/// character. Any other tag is left in the words for the chat to escape.
/// </summary>
public static class WGChatStyle
{
    /// <summary>One colour, by name or hex: <c>[color=red]</c>.</summary>
    public const string ColorTag = "color";

    /// <summary>Two to eight colours blended across the words: <c>[gradient=red,blue]</c>.</summary>
    public const string GradientTag = "gradient";

    /// <summary>A rainbow that drifts along the words; it counts as their colour.</summary>
    public const string RainbowTag = "rainbow";

    /// <summary>Letters that tremble.</summary>
    public const string ShakeTag = "shake";

    /// <summary>Letters that rise and fall.</summary>
    public const string WaveTag = "wave";

    /// <summary>Letters that now and then flicker to others.</summary>
    public const string ScrambleTag = "scramble";

    /// <summary>The most colours one gradient takes.</summary>
    public const int MaxGradientColors = 8;

    /// <summary>How far round the colours a rainbow goes from one character to the next.</summary>
    public const float RainbowStep = 0.06f;

    /// <summary>The longest a tag can be, so a lone bracket doesn't search the whole message for its end.</summary>
    private const int MaxTagLength = 160;

    /// <summary>The tags that colour, and the tags that move.</summary>
    private static readonly string[] ColorTags = { ColorTag, GradientTag, RainbowTag };
    private static readonly string[] MotionTags = { ShakeTag, WaveTag, ScrambleTag };

    /// <summary>One tag as typed: its name, its colours, and the index just after it.</summary>
    private readonly record struct Tag(string Name, bool Closes, int[] Colors, int End);

    /// <summary>A stretch of the words under one tag.</summary>
    private sealed class Stretch
    {
        public string Name = string.Empty;
        public int[] Colors = Array.Empty<int>();
        public int Start;
        public int End;
    }

    /// <summary>
    /// Takes the style tags off a typed message. A tag left open runs to the end and a close tag with nothing to close is
    /// dropped. Under several, a character takes the innermost colour or rainbow and the innermost motion. A backslash
    /// before a tag leaves it as text.
    /// </summary>
    public static WGStyledText Parse(string typed)
    {
        if (!typed.Contains('['))
            return new WGStyledText(typed);

        var words = new StringBuilder(typed.Length);
        var owners = new List<(int Color, int Motion)>(typed.Length);
        var stretches = new List<Stretch>();
        // The open tags of each name, so a message made of nothing but tags is read in one pass.
        var open = new Dictionary<string, Stack<int>>();
        foreach (var name in ColorTags.Concat(MotionTags))
        {
            open[name] = new Stack<int>();
        }

        var owner = (Color: -1, Motion: -1);
        var found = false;

        for (var i = 0; i < typed.Length; i++)
        {
            // An escaped character and its backslash both stay; the chat's own escaping deals with them.
            var escaped = typed[i] == '\\' && i + 1 < typed.Length && typed[i + 1] is '[' or '\\';
            if (!escaped && TryReadTag(typed, i, out var tag))
            {
                found = true;
                i = tag.End - 1;
                if (tag.Closes)
                {
                    Close(tag.Name);
                }
                else
                {
                    open[tag.Name].Push(stretches.Count);
                    stretches.Add(new Stretch { Name = tag.Name, Colors = tag.Colors, Start = words.Length, End = -1 });
                }

                owner = (Innermost(ColorTags), Innermost(MotionTags));
                continue;
            }

            words.Append(typed[i]);
            owners.Add(owner);
            if (!escaped)
                continue;

            i++;
            words.Append(typed[i]);
            owners.Add(owner);
        }

        if (!found)
            return new WGStyledText(typed);

        var text = words.ToString();
        var styles = new WGCharStyle[text.Length];
        var styled = false;
        for (var i = 0; i < styles.Length; i++)
        {
            var style = default(WGCharStyle);
            if (owners[i].Color >= 0)
            {
                var stretch = stretches[owners[i].Color];
                var end = stretch.End < 0 ? text.Length : stretch.End;
                style = stretch.Name == RainbowTag
                    ? style.WithRainbow()
                    : style.WithColor(Blend(stretch.Colors, i - stretch.Start, end - stretch.Start));
            }

            if (owners[i].Motion >= 0)
                style = style.WithMotion(MotionOf(stretches[owners[i].Motion].Name));

            styles[i] = style;
            styled |= !style.IsNone;
        }

        return new WGStyledText(text, styled ? styles : null);

        // Closes the innermost open tag of this name; tags of different names may cross.
        void Close(string name)
        {
            if (open[name].TryPop(out var closed))
                stretches[closed].End = words.Length;
        }

        // The innermost open tag of these names, the one opened last, which owns the characters typed now; -1 for none.
        int Innermost(string[] names)
        {
            var innermost = -1;
            foreach (var name in names)
            {
                if (open[name].TryPeek(out var last))
                    innermost = Math.Max(innermost, last);
            }

            return innermost;
        }
    }

    /// <summary>
    /// The words with at most <paramref name="letters"/> letters moving: the motion of any after that is dropped, and a
    /// rainbow there keeps still. With a limit of 0 nothing moves.
    /// </summary>
    public static WGStyledText LimitMotion(WGStyledText words, int letters)
    {
        return LimitMotion(words, ref letters);
    }

    /// <summary>
    /// As <see cref="LimitMotion(WGStyledText, int)"/>, taking the moving letters from <paramref name="budget"/>, so
    /// several parts of one message share it.
    /// </summary>
    public static WGStyledText LimitMotion(WGStyledText words, ref int budget)
    {
        if (words.Styles == null)
            return words;

        WGCharStyle[]? limited = null;
        var none = budget <= 0;
        for (var i = 0; i < words.Styles.Length; i++)
        {
            // A space moves with the letters around it and doesn't count against the limit, unless nothing may move.
            if (!words.Styles[i].Moves || !none && (char.IsWhiteSpace(words.Text[i]) || budget-- > 0))
                continue;

            limited ??= (WGCharStyle[]) words.Styles.Clone();
            limited[i] = Still(words.Styles[i], i);
        }

        return limited == null ? words : new WGStyledText(words.Text, limited);
    }

    /// <summary>
    /// The words coloured <paramref name="colors"/> from end to end, as one gradient, wherever the player gave no colour.
    /// With <paramref name="radioVoice"/> they are marked as a voice colour on the radio, which each listener shows or not.
    /// </summary>
    public static WGStyledText Underlay(WGStyledText words, int[] colors, bool radioVoice = false)
    {
        if (colors.Length == 0 || words.Text.Length == 0)
            return words;

        var styles = new WGCharStyle[words.Text.Length];
        for (var i = 0; i < styles.Length; i++)
        {
            var typed = words.Styles?[i] ?? default;
            if (!typed.HasColor && !typed.Rainbow)
            {
                typed = typed.WithColor(Blend(colors, i, styles.Length));
                if (radioVoice)
                    typed = typed.WithRadioVoice();
            }

            styles[i] = typed;
        }

        return new WGStyledText(words.Text, styles);
    }

    /// <summary>A character's style without its motion; the rainbow becomes the colour it has at <paramref name="index"/>.</summary>
    public static WGCharStyle Still(WGCharStyle style, int index)
    {
        return (style.Rainbow ? style.WithColor(Pack(RainbowAt(index, 0f))) : style).WithMotion(WGMotion.None);
    }

    /// <summary>The rainbow's colour at a character, <paramref name="turn"/> of the way round from where it starts.</summary>
    public static Color RainbowAt(int index, float turn)
    {
        return Color.FromHsv(new Vector4((turn + index * RainbowStep) % 1f, 0.55f, 1f, 1f));
    }

    /// <summary>
    /// How many characters at the start of <paramref name="typed"/> are style tags and the spaces between them; 0 when it
    /// opens with none.
    /// </summary>
    public static int LeadingTags(string typed)
    {
        var end = 0;
        for (var at = 0; ; at++)
        {
            if (TryReadTag(typed, at, out var tag))
            {
                end = tag.End;
                at = end - 1;
            }
            else if (at >= typed.Length || !char.IsWhiteSpace(typed[at]))
            {
                return end;
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="typed"/> opens with a style tag's name, even if the tag isn't finished or can't be read, as
    /// in <c>[color=red hi</c>. Such a message was never meant for a channel whose prefix is a bracket.
    /// </summary>
    public static bool OpensLikeTag(string typed)
    {
        if (!typed.StartsWith('['))
            return false;

        var end = 1;
        while (end < typed.Length && typed[end] is '/' or ' ')
        {
            end++;
        }

        var start = end;
        while (end < typed.Length && char.IsLetter(typed[end]))
        {
            end++;
        }

        var name = typed.Substring(start, end - start).ToLowerInvariant();
        var after = typed.Substring(end).TrimStart();
        if (!IsStyle(name))
            return false;

        // A tag that takes no value may be left with nothing after its name at all, as in "[wave listen".
        return after.Length > 0 && after[0] is '=' or ']' || !Colors(name) || name == RainbowTag;
    }

    /// <summary>The motion a tag gives, or none for a tag that colours.</summary>
    public static WGMotion MotionOf(string name)
    {
        return name switch
        {
            ShakeTag => WGMotion.Shake,
            WaveTag => WGMotion.Wave,
            ScrambleTag => WGMotion.Scramble,
            _ => WGMotion.None,
        };
    }

    /// <summary>The colour <paramref name="index"/> of <paramref name="length"/> steps along a row of colours.</summary>
    public static int Blend(int[] colors, int index, int length)
    {
        if (colors.Length == 1 || length <= 1)
            return colors[0];

        var along = (float) index / (length - 1) * (colors.Length - 1);
        var step = Math.Min((int) along, colors.Length - 2);
        return Mix(colors[step], colors[step + 1], along - step);
    }

    /// <summary>A colour <paramref name="amount"/> of the way from one to another.</summary>
    public static int Mix(int from, int to, float amount)
    {
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);

        int Channel(int shift)
        {
            var a = from >> shift & 0xFF;
            var b = to >> shift & 0xFF;
            return (int) MathF.Round(a + (b - a) * amount);
        }
    }

    /// <summary>A colour as <c>0xRRGGBB</c>; its opacity is dropped, so text can't be hidden.</summary>
    public static int Pack(Color color)
    {
        return Channel(color.R) << 16 | Channel(color.G) << 8 | Channel(color.B);

        int Channel(float value)
        {
            return (int) MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
        }
    }

    /// <summary>The colour of a packed <c>0xRRGGBB</c>.</summary>
    public static Color Unpack(int color)
    {
        return new Color((byte) (color >> 16 & 0xFF), (byte) (color >> 8 & 0xFF), (byte) (color & 0xFF));
    }

    /// <summary>A packed colour as typed in a tag, <c>#rrggbb</c>.</summary>
    public static string Hex(int color)
    {
        return $"#{color & 0xFFFFFF:x6}";
    }

    /// <summary>Reads a row of colours as typed in a tag, names or hex with commas between; false when one can't be read.</summary>
    public static bool TryReadColors(string typed, out int[] colors)
    {
        var values = typed.Split(',');
        colors = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            // Lower case without the culture, or a Turkish one reads WHITE with a dotless i.
            if (!Color.TryParse(values[i].Trim().ToLowerInvariant(), out var color))
                return false;

            colors[i] = Pack(color);
        }

        return true;
    }

    /// <summary>Whether a tag sets the colour, so that only the innermost of several counts, rather than the motion.</summary>
    public static bool Colors(string name)
    {
        return name is ColorTag or GradientTag or RainbowTag;
    }

    /// <summary>Reads the style tag that starts at <paramref name="start"/>: its name, whether it closes, and the index after it.</summary>
    public static bool TryReadTag(string typed, int start, out string name, out bool closes, out int end)
    {
        var read = TryReadTag(typed, start, out var tag);
        (name, closes, end) = read ? (tag.Name, tag.Closes, tag.End) : (string.Empty, false, start);
        return read;
    }

    /// <summary>Whether a tag's name is one of the style tags.</summary>
    private static bool IsStyle(string name)
    {
        return Colors(name) || MotionOf(name) != WGMotion.None;
    }

    /// <summary>Reads the style tag that starts at <paramref name="start"/>; false for anything else.</summary>
    private static bool TryReadTag(string typed, int start, out Tag tag)
    {
        tag = default;
        if (start >= typed.Length || typed[start] != '[')
            return false;

        var end = typed.IndexOf(']', start, Math.Min(MaxTagLength, typed.Length - start));
        if (end < 0)
            return false;

        var content = typed.Substring(start + 1, end - start - 1).Trim();
        if (content.StartsWith('/'))
        {
            var closed = content.Substring(1).Trim().ToLowerInvariant();
            tag = new Tag(closed, true, Array.Empty<int>(), end + 1);
            return IsStyle(closed);
        }

        var equals = content.IndexOf('=');
        var name = (equals < 0 ? content : content.Substring(0, equals)).Trim().ToLowerInvariant();
        if (name is not (ColorTag or GradientTag))
        {
            tag = new Tag(name, false, Array.Empty<int>(), end + 1);
            return equals < 0 && IsStyle(name);
        }

        if (equals < 0 || !TryReadColors(content.Substring(equals + 1).Trim().Trim('"'), out var colors))
            return false;

        tag = new Tag(name, false, colors, end + 1);
        return name == ColorTag ? colors.Length == 1 : colors.Length is >= 2 and <= MaxGradientColors;
    }
}
