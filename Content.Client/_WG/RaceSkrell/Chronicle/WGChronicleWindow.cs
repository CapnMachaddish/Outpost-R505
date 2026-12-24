using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceSkrell.Chronicle;

/// <summary>An open chronicle: its pages, newest first, and for its keeper the page of this shift.</summary>
public sealed class WGChronicleWindow : DefaultWindow
{
    private static readonly Color MutedColor = Color.FromHex("#9FB4C7");

    private readonly BoxContainer _pages;
    private readonly BoxContainer _writing;
    private readonly Label _count;
    private readonly RichTextLabel _hint;
    private readonly TextEdit _text;
    private readonly WGWarnButton _write;

    private bool _saving;
    private bool _written;

    /// <summary>The keeper confirmed this shift's page.</summary>
    public event Action<string>? WritePressed;

    /// <summary>The keeper wants to read a page aloud.</summary>
    public event Action<int>? ReadPressed;

    public WGChronicleWindow()
    {
        Title = Loc.GetString("wg-chronicle-title");
        MinSize = new Vector2(380, 320);
        SetSize = new Vector2(460, 560);

        _pages = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            HorizontalExpand = true,
        };
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { _pages },
        };

        _hint = new RichTextLabel { HorizontalExpand = true };
        _text = new TextEdit
        {
            HorizontalExpand = true,
            MinHeight = 110,
            Placeholder = new Rope.Leaf(Loc.GetString("wg-chronicle-placeholder")),
        };
        _text.OnTextChanged += _ => RefreshButton();
        _count = new Label { FontColorOverride = MutedColor, HorizontalExpand = true };
        _write = new WGWarnButton
        {
            Text = Loc.GetString("wg-chronicle-write"),
            Warning = Loc.GetString("wg-chronicle-write-warning"),
        };
        _write.OnConfirmed += _ =>
        {
            // What is typed after the page is sent would go with it once it is stored.
            _saving = true;
            RefreshButton();
            WritePressed?.Invoke(Rope.Collapse(_text.TextRope));
        };

        _writing = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Visible = false,
            Children =
            {
                _text,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    Children = { _count, _write },
                },
            },
        };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(6),
            Children = { scroll, _hint, _writing },
        });
    }

    /// <summary>Shows the pages. What the keeper typed stays until that text is stored, so a save that fails loses nothing.</summary>
    public void ShowPages(WGChroniclePagesMessage state, bool keeper)
    {
        _saving = state.Saving;
        _written = state.Written;
        _pages.RemoveAllChildren();
        foreach (var page in state.Pages)
        {
            _pages.AddChild(MakePage(page, keeper));
        }

        if (state.Pages.Count == 0)
            _pages.AddChild(MakeText(Loc.GetString(state.Blank ? "wg-chronicle-blank" : "wg-chronicle-no-pages"), MutedColor));

        _hint.Visible = keeper;
        _hint.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString(state.Written ? "wg-chronicle-hint-sign" : "wg-chronicle-hint-write")),
            defaultColor: MutedColor);
        if (state.Written && !state.Refused && _text.TextLength > 0)
            _text.TextRope = Rope.Leaf.Empty;

        // Text that was turned away stays to be copied, though there is no page left for it.
        _writing.Visible = keeper && (!state.Written || _text.TextLength > 0);

        RefreshButton();
    }

    private Control MakePage(WGChroniclePage page, bool keeper)
    {
        var top = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("wg-chronicle-page", ("round", page.Round)),
                    FontColorOverride = MutedColor,
                    HorizontalExpand = true,
                },
            },
        };
        if (keeper)
        {
            var read = new Button { Text = Loc.GetString("wg-chronicle-read") };
            read.OnPressed += _ => ReadPressed?.Invoke(page.Id);
            top.AddChild(read);
        }

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Children = { top, MakeText(page.Text, Color.White) },
        };
        if (page.Signatures.Count > 0)
            box.AddChild(MakeText(Loc.GetString("wg-chronicle-signed-by", ("names", string.Join(", ", page.Signatures))), MutedColor));

        return box;
    }

    // Set as plain text, so nothing written in a page works as markup.
    private static RichTextLabel MakeText(string text, Color color)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromUnformatted(text), defaultColor: color);
        return label;
    }

    private void RefreshButton()
    {
        _text.Editable = !_saving;
        var length = _text.TextLength;
        _count.Text = Loc.GetString("wg-chronicle-count", ("count", length), ("max", WGChronicleRules.MaxText));
        _write.Disabled = _saving || _written || length is 0 or > WGChronicleRules.MaxText;
    }
}
