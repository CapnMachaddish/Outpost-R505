using System.Numerics;
using Content.Shared._WG.Guidebook.Signals;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// The small form behind a page's Report a problem button: the page's name, an optional section, what is wrong and
/// Send. It only checks the text's length and raises <see cref="Sent"/>; the window sends the report.
/// </summary>
public sealed class WGGuideReportWindow : DefaultWindow
{
    private readonly OptionButton _section;
    private readonly TextEdit _text;
    private readonly Label _count;
    private readonly RichTextLabel _status;
    private readonly Button _send;
    private readonly List<string?> _slugs = new() { null };
    private bool _done;

    /// <summary>The page this form reports on.</summary>
    public string Page { get; }

    /// <summary>The hash of the page text the player read.</summary>
    public string Hash { get; }

    /// <summary>Raised by Send with the chosen section's slug, or null for the whole page, and the text.</summary>
    public event Action<string?, string>? Sent;

    public WGGuideReportWindow(string page, string hash, string title, IReadOnlyList<(string Text, string Slug)> headings,
        string? section)
    {
        Page = page;
        Hash = hash;
        Title = Loc.GetString("wg-guidebook-report-title");
        SetSize = new Vector2(420, 340);
        MinSize = new Vector2(320, 260);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            VerticalExpand = true,
            HorizontalExpand = true,
        };
        box.AddChild(new Label { Text = Loc.GetString("wg-guidebook-report-page", ("page", title)), ClipText = true });

        _section = new OptionButton { HorizontalExpand = true };
        _section.AddItem(Loc.GetString("wg-guidebook-report-section-whole"), 0);
        foreach (var (text, slug) in headings)
        {
            _section.AddItem(text, _slugs.Count);
            _slugs.Add(slug);
        }

        _section.OnItemSelected += args => _section.SelectId(args.Id);
        var current = section == null ? -1 : _slugs.IndexOf(section);
        _section.SelectId(current > 0 ? current : 0);

        var sectionRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        sectionRow.AddChild(new Label { Text = Loc.GetString("wg-guidebook-report-section") });
        sectionRow.AddChild(_section);
        sectionRow.Visible = headings.Count > 0;
        box.AddChild(sectionRow);

        _text = new TextEdit
        {
            MinSize = new Vector2(0, 120),
            VerticalExpand = true,
            HorizontalExpand = true,
            Placeholder = new Rope.Leaf(Loc.GetString("wg-guidebook-report-placeholder")),
        };
        _text.OnTextChanged += _ => UpdateCount();
        box.AddChild(_text);

        _count = new Label { FontColorOverride = Color.DarkGray };
        box.AddChild(_count);

        var actions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        _status = new RichTextLabel { HorizontalExpand = true };
        _send = new Button { Text = Loc.GetString("wg-guidebook-report-send") };
        _send.OnPressed += _ => OnSend();
        actions.AddChild(_status);
        actions.AddChild(_send);
        box.AddChild(actions);

        Contents.AddChild(box);
        UpdateCount();
    }

    /// <summary>Shows that the report went in, and stops a second send.</summary>
    public void ShowSent(int id)
    {
        _done = true;
        _status.SetMessage(Loc.GetString("wg-guidebook-report-sent", ("id", id)));
        _text.Editable = false;
        _send.Disabled = true;
    }

    /// <summary>Shows why the report was refused and lets the player try again.</summary>
    public void ShowError(string text)
    {
        _status.SetMessage(text);
        UpdateCount();
    }

    private void OnSend()
    {
        var text = Rope.Collapse(_text.TextRope).Trim();
        if (_done || WGGuideReportRules.CleanText(text) == null)
            return;

        _send.Disabled = true;
        _status.SetMessage(Loc.GetString("wg-guidebook-report-sending"));
        Sent?.Invoke(_slugs[_section.SelectedId], text);
    }

    private void UpdateCount()
    {
        var length = Rope.Collapse(_text.TextRope).Trim().Length;
        _count.Text = Loc.GetString("wg-guidebook-report-count", ("count", length), ("max", WGGuideReportRules.MaxTextLength));
        _count.FontColorOverride = length > WGGuideReportRules.MaxTextLength ? Color.IndianRed : Color.DarkGray;
        _send.Disabled = _done || length < WGGuideReportRules.MinTextLength || length > WGGuideReportRules.MaxTextLength;
    }
}
