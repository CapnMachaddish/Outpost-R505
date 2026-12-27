using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The chat's gradient, rainbow and motion tags on written paper. Paper reads its own tags, such as <c>[bold]</c>,
/// <c>[head=1]</c> and <c>[color=red]</c>, so those stay as typed, and the words between them go in the tag styled chat is
/// drawn with.
/// </summary>
public static class WGPaperStyle
{
    // Anything the rich text parser could take for a tag; a parameter in quotes may hold brackets. The groups never give
    // characters back, or a long unfinished tag would be tried again from every letter of it.
    private static readonly Regex Tag = new(@"\G\[(?>\s*)/?(?>\s*)(\p{L}(?>[\p{L}\p{Nd}]*))(?>(?:""(?>(?:\\.|[^""\\])*)""|[^\[\]""])*)\]", RegexOptions.Singleline);

    /// <summary>A piece of the page: a tag as typed, or escaped text with where its characters are among those drawn.</summary>
    private readonly record struct Piece(string Source, int Start, int Length);

    /// <summary>
    /// The markup to draw a page with. At most <paramref name="letters"/> of it move, and with <paramref name="enabled"/>
    /// off the style tags only come off. A page with none of them comes back as it was.
    /// </summary>
    public static string Markup(string typed, int letters, bool enabled = true)
    {
        if (!typed.Contains('['))
            return typed;

        var pieces = new List<Piece>();
        var source = new StringBuilder();
        var drawn = new StringBuilder(typed.Length);
        var owners = new List<(int Color, int Motion)>(typed.Length);
        var stretches = new WGStyleStretches();
        var changed = false;

        for (var i = 0; i < typed.Length; i++)
        {
            // A backslash before one of these is left out when the page is drawn.
            if (typed[i] == '\\' && i + 1 < typed.Length && typed[i + 1] is '\\' or '[' or ']' or '/')
            {
                i++;
                Draw(typed[i]);
                continue;
            }

            if (typed[i] != '[')
            {
                Draw(typed[i]);
                continue;
            }

            var styles = WGChatStyle.TryReadTag(typed, i, out var name, out var closes, out var colors, out var end);
            if (styles && name != WGChatStyle.ColorTag)
            {
                changed = true;
                Turn(name, closes, colors);
                i = end - 1;
                continue;
            }

            var tag = Tag.Match(typed, i);
            if (!tag.Success || !IsTag(tag.Value))
            {
                Draw(typed[i]);
                continue;
            }

            // The drawing tag is only ever written here. One a player typed shows as text.
            if (tag.Groups[1].Value.Equals(WGChatStyleWire.TagName, StringComparison.OrdinalIgnoreCase))
            {
                changed = true;
                Draw(typed[i]);
                continue;
            }

            // Paper colours this one itself, but it still takes over from a gradient around it.
            if (styles)
                Turn(name, closes, Array.Empty<int>());

            Flush();
            pieces.Add(new Piece(tag.Value, drawn.Length, 0));
            i += tag.Length - 1;
        }

        if (!changed)
            return typed;

        Flush();
        var words = new WGStyledText(drawn.ToString());
        if (enabled)
        {
            var styles = new WGCharStyle[owners.Count];
            for (var i = 0; i < styles.Length; i++)
            {
                styles[i] = stretches.Style(owners[i], i, styles.Length);
            }

            words = WGChatStyle.LimitMotion(new WGStyledText(words.Text, styles), letters);
        }

        var markup = new StringBuilder(typed.Length + 64);
        foreach (var piece in pieces)
        {
            var styles = words.Slice(piece.Start, piece.Length).Styles;
            if (styles == null || styles.All(style => style.IsNone))
                markup.Append(piece.Source);
            else
                markup.Append(WGChatStyleWire.Open(styles, paper: true)).Append(piece.Source).Append(WGChatStyleWire.Close);
        }

        return markup.ToString();

        void Draw(char character)
        {
            // Escaped, so text on either side of a tag that came off can't join into a new one.
            if (character is '[' or '\\')
                source.Append('\\');

            source.Append(character);
            drawn.Append(character);
            owners.Add(stretches.Owner);
        }

        void Turn(string name, bool closes, int[] colors)
        {
            if (closes)
                stretches.Close(name, drawn.Length);
            else
                stretches.Open(name, colors, drawn.Length);
        }

        void Flush()
        {
            if (source.Length == 0)
                return;

            var start = pieces.Count == 0 ? 0 : pieces[^1].Start + pieces[^1].Length;
            pieces.Add(new Piece(source.ToString(), start, drawn.Length - start));
            source.Clear();
        }
    }

    /// <summary>Whether the rich text parser reads this as a tag. One it can't, such as <c>[foo=!]</c>, is drawn as text.</summary>
    private static bool IsTag(string tag)
    {
        return FormattedMessage.TryParse(tag, out var nodes, out _) && nodes.Count > 0 && nodes[0].Name != null;
    }
}
