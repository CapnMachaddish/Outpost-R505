using System.Linq;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._WG.TitleScreen;

/// <summary>
/// Gives rich text labels a font and a text colour of the panel's choosing. A <see cref="RichTextLabel"/> has no
/// override for either: its font comes only from a style rule, and its text colour only from the call that sets its
/// message. So the font is a rule added to a copy of the active sheet that these labels alone use, and the colour is put
/// back whenever the game gives a label a new message.
/// </summary>
public sealed class WGRichFieldText
{
    private const string ClassPrefix = "WGTitleField";

    private readonly List<Entry> _entries = new();

    /// <summary>Sets a label's font and colour; null leaves the skin's. Takes effect at <see cref="Commit"/>.</summary>
    public void Set(RichTextLabel label, Font? font, Color? color)
    {
        var entry = _entries.FirstOrDefault(candidate => candidate.Label == label);
        if (entry == null)
        {
            entry = new Entry(label, ClassPrefix + _entries.Count);
            _entries.Add(entry);
        }

        entry.Font = font;
        entry.Color = color;
    }

    /// <summary>Puts the fonts into a sheet built on the given one and recolours every label.</summary>
    public void Commit(Stylesheet? active)
    {
        var sized = _entries.Where(entry => entry.Font != null).ToList();
        Stylesheet? sheet = null;
        if (sized.Count > 0 && active != null)
        {
            // Added last, so each wins over the lobby's own rule for the label at the same specificity.
            var rules = active.Rules.ToList();
            foreach (var entry in sized)
            {
                rules.Add(Element<RichTextLabel>().Class(entry.StyleClass).Prop(Label.StylePropertyFont, entry.Font!));
            }

            sheet = new Stylesheet(rules);
        }

        foreach (var entry in _entries)
        {
            if (entry.Font != null && sheet != null)
                entry.Label.AddStyleClass(entry.StyleClass);
            else
                entry.Label.RemoveStyleClass(entry.StyleClass);
            entry.Label.Stylesheet = entry.Font != null ? sheet : null;
            Recolour(entry);
        }
    }

    /// <summary>Recolours the labels the game has given a new message since the last look.</summary>
    public void Sync()
    {
        foreach (var entry in _entries)
        {
            if (entry.Color != null && !ReferenceEquals(entry.Label.Nodes, entry.Seen))
                Recolour(entry);
        }
    }

    private static void Recolour(Entry entry)
    {
        if (entry.Color == null && !entry.Coloured)
            return;

        // The lobby sets these labels' messages with the default tags, as this does.
        if (entry.Label.GetFormattedMessage() is { } message)
            entry.Label.SetMessage(message, entry.Color);
        entry.Seen = entry.Label.Nodes;
        entry.Coloured = entry.Color != null;
    }

    private sealed class Entry
    {
        public readonly RichTextLabel Label;
        public readonly string StyleClass;
        public Font? Font;
        public Color? Color;

        /// <summary>The message's nodes when the colour was last applied; the game's next message brings others.</summary>
        public IReadOnlyList<MarkupNode>? Seen;

        /// <summary>Whether the label's message now carries a colour of the panel's.</summary>
        public bool Coloured;

        public Entry(RichTextLabel label, string styleClass)
        {
            Label = label;
            StyleClass = styleClass;
        }
    }
}
