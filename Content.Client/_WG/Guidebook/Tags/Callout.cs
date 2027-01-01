using System.Diagnostics.CodeAnalysis;
using Content.Client.Guidebook.Richtext;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.Tags;

/// <summary>
/// <c>&lt;Callout Kind="tip|warning|note"&gt;...&lt;/Callout&gt;</c>: a boxed aside with a coloured left edge and a short
/// label over its children. The kind defaults to note.
/// </summary>
[UsedImplicitly]
public sealed class Callout : BoxContainer, IDocumentTag
{
    private const float EdgeWidth = 4f;

    /// <summary>The edge and label colour of each kind; the home page legend shows them too.</summary>
    public static readonly Color TipColor = Color.FromHex("#5FBF73");
    public static readonly Color WarningColor = Color.FromHex("#E0A33A");
    public static readonly Color NoteColor = Color.FromHex("#6FA3E0");
    private static readonly Color BackColor = Color.FromHex("#1E2128");
    private static readonly Color BorderColor = Color.FromHex("#3A3F4B");

    private Color _edge = NoteColor;
    private bool _hasLabel;

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 4, 0, 12);

        var kind = args.TryGetValue("Kind", out var given) ? given.Trim().ToLowerInvariant() : "note";
        string label;
        switch (kind)
        {
            case "tip":
                _edge = TipColor;
                label = "wg-guidebook-callout-tip";
                break;
            case "warning":
                _edge = WarningColor;
                label = "wg-guidebook-callout-warning";
                break;
            default:
                if (kind != "note")
                    Logger.GetSawmill("guidebook").Warning($"Callout Kind \"{kind}\" isn't tip, warning or note; drawing a note.");

                _edge = NoteColor;
                label = "wg-guidebook-callout-note";
                break;
        }

        AddChild(new Label
        {
            Text = Loc.GetString(label),
            FontColorOverride = _edge,
            StyleClasses = { "LabelKeyText" },
        });
        _hasLabel = true;

        control = this;
        return true;
    }

    protected override void ChildAdded(Control newChild)
    {
        base.ChildAdded(newChild);

        // Inset every child from the coloured edge; the label also clears the top border.
        var margin = newChild.Margin;
        var top = _hasLabel ? margin.Top : margin.Top + 6;
        newChild.Margin = new Thickness(margin.Left + EdgeWidth + 8, top, margin.Right + 8, margin.Bottom + 2);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var size = PixelSize;
        var box = new UIBox2(0, 0, size.X, size.Y);
        handle.DrawRect(box, BackColor);
        handle.DrawRect(box, BorderColor, filled: false);
        handle.DrawRect(new UIBox2(0, 0, EdgeWidth * UIScale, size.Y), _edge);
        base.Draw(handle);
    }
}
