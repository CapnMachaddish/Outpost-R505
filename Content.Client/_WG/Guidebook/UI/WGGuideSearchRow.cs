using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>One search result: the page title, where it sits in the contents, why it matched and a marked snippet.</summary>
public sealed class WGGuideSearchRow : ContainerButton
{
    private static readonly Color SelectedColor = Color.FromHex("#2F3D52");
    private static readonly Color HoverColor = Color.FromHex("#252E3B");
    private static readonly Color PathColor = Color.DarkGray;
    private static readonly Color ReasonColor = Color.FromHex("#9FB6D9");
    private static readonly Color SnippetColor = Color.FromHex("#D0D0D0");

    private readonly StyleBoxFlat _background = new() { BackgroundColor = Color.Transparent };
    private bool _selected;

    public WGGuideSearchRow(string title, string path, string? reason, string snippet)
    {
        HorizontalExpand = true;
        Margin = new Thickness(0, 0, 0, 2);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(6, 4),
        };
        box.AddChild(new Label { Text = title, StyleClasses = { "LabelKeyText" }, ClipText = true });

        if (path.Length > 0)
            box.AddChild(new Label { Text = path, FontColorOverride = PathColor, ClipText = true });

        if (reason != null)
            box.AddChild(new Label { Text = reason, FontColorOverride = ReasonColor, ClipText = true });

        if (snippet.Length > 0)
        {
            var text = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 2, 0, 0) };
            text.SetMessage(FormattedMessage.FromMarkupPermissive(snippet), SnippetColor);
            box.AddChild(text);
        }

        var panel = new PanelContainer { PanelOverride = _background, HorizontalExpand = true };
        panel.AddChild(box);
        AddChild(panel);
    }

    /// <summary>Whether the row is the one Enter opens.</summary>
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            UpdateBackground();
        }
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        UpdateBackground();
    }

    private void UpdateBackground()
    {
        _background.BackgroundColor = _selected
            ? SelectedColor
            : DrawMode == DrawModeEnum.Hover ? HoverColor : Color.Transparent;
    }
}
