using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>Pages with fewer headings show no outline.</summary>
    public const int OutlineMinHeadings = 3;

    // Style classes the page parser gives #, ## and ### headings (DocumentParsingManager.static.cs).
    private const string HeadingStyle1 = "LabelHeadingBigger";
    private const string HeadingStyle2 = "LabelHeading";
    private const string HeadingStyle3 = "LabelKeyText";

    // Frames to wait after a page is shown, so it has been laid out before scrolling to an anchor.
    private const int OutlineLayoutFrames = 2;

    private static readonly Color OutlineColor = Color.FromHex("#9FB6D9");
    private static readonly Color OutlineHoverColor = Color.LightSkyBlue;
    private static readonly Color OutlineCurrentColor = Color.White;

    private Button _outlineToggle = default!;
    private BoxContainer _outlineList = default!;
    private readonly List<RichTextLabel> _outlineRows = new();
    private readonly List<string> _outlineTexts = new();
    private Control?[] _outlineTargets = Array.Empty<Control?>();
    private bool _outlineWanted = true;
    private int _outlineCurrent = -1;
    private int _outlineDrawn;
    private int _outlineFrames;
    private string? _outlineAnchor;

    partial void InitOutline()
    {
        _outlineToggle = new Button
        {
            Text = Loc.GetString("wg-guidebook-outline-toggle"),
            ToolTip = Loc.GetString("wg-guidebook-outline-toggle-tooltip"),
            ToggleMode = true,
            Pressed = true,
            Disabled = true,
        };
        _outlineToggle.OnToggled += args =>
        {
            _outlineWanted = args.Pressed;
            UpdateOutlineVisibility();
        };
        ToolbarExtras.AddChild(_outlineToggle);

        _outlineList = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(8, 0, 6, 6),
        };
        var scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(_outlineList);
        OutlineHost.AddChild(new Label
        {
            Text = Loc.GetString("wg-guidebook-outline-title"),
            StyleClasses = { HeadingStyle3 },
            Margin = new Thickness(8, 4, 6, 4),
        });
        OutlineHost.AddChild(scroll);

        PageShown += OnOutlinePageShown;
        HomeShown += () =>
        {
            ClearOutline();
            UpdateOutlineVisibility();
        };
        PageScroll.OnScrolled += UpdateOutlineMark;
    }

    /// <summary>Scrolls the open page to the heading with this slug. False if it has none drawn.</summary>
    public bool ScrollToAnchor(string slug)
    {
        if (CurrentPage is not { } page)
            return false;

        var headings = page.Headings;
        for (var i = 0; i < headings.Count && i < _outlineTargets.Length; i++)
        {
            if (headings[i].Slug == slug)
                return ScrollToHeading(i);
        }

        return false;
    }

    private void OnOutlinePageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        BuildOutline(page);
        UpdateOutlineVisibility();
        _outlineAnchor = anchor;
        _outlineFrames = OutlineLayoutFrames;
    }

    /// <summary>Called each frame by the search ticker: scrolls to a pending anchor once the page is laid out.</summary>
    private void OutlineTick()
    {
        if (_outlineFrames <= 0)
            return;

        _outlineFrames--;
        if (_outlineFrames > 0)
            return;

        if (_outlineAnchor is { } anchor)
        {
            _outlineAnchor = null;
            ScrollToAnchor(anchor);
        }

        UpdateOutlineMark();
    }

    private void BuildOutline(WGGuidePage page)
    {
        ClearOutline();
        var headings = page.Headings;
        _outlineTargets = PairHeadings(headings);

        for (var i = 0; i < headings.Count; i++)
        {
            var heading = headings[i];
            var index = i;
            var drawn = _outlineTargets[i] != null;
            if (drawn)
                _outlineDrawn++;

            // A heading the parser kept inside a paragraph has nothing to scroll to; its row keeps its place, unseen.
            // Rich text so a long heading wraps in the narrow column instead of being cut off.
            var row = new RichTextLabel
            {
                Visible = drawn,
                HorizontalExpand = true,
                MouseFilter = MouseFilterMode.Stop,
                DefaultCursorShape = CursorShape.Hand,
                Margin = new Thickness(12 * (Math.Clamp(heading.Level, 1, 3) - 1), 1, 0, 1),
            };
            _outlineRows.Add(row);
            _outlineTexts.Add(WGGuidePageText.Plain(heading.Text));
            SetOutlineColor(index, OutlineColor);
            row.OnMouseEntered += _ => SetOutlineColor(index, OutlineHoverColor);
            row.OnMouseExited += _ => SetOutlineColor(index, index == _outlineCurrent ? OutlineCurrentColor : OutlineColor);
            row.OnKeyBindDown += args =>
            {
                if (args.Function != EngineKeyFunctions.UIClick)
                    return;

                args.Handle();
                ScrollToHeading(index);
            };
            _outlineList.AddChild(row);
        }
    }

    /// <summary>Draws an outline row's heading text in a colour.</summary>
    private void SetOutlineColor(int index, Color color)
    {
        if (index < 0 || index >= _outlineRows.Count)
            return;

        _outlineRows[index].SetMessage(FormattedMessage.FromUnformatted(_outlineTexts[index]), color);
    }

    private void ClearOutline()
    {
        foreach (var row in _outlineRows)
        {
            row.Orphan();
        }

        _outlineRows.Clear();
        _outlineTexts.Clear();
        _outlineTargets = Array.Empty<Control?>();
        _outlineCurrent = -1;
        _outlineDrawn = 0;
        _outlineAnchor = null;
        _outlineFrames = 0;
    }

    /// <summary>Shows the outline on a page with enough drawn headings, unless it was toggled off or results are showing.</summary>
    private void UpdateOutlineVisibility()
    {
        var enough = CurrentPage != null && _outlineDrawn >= OutlineMinHeadings;
        _outlineToggle.Disabled = !enough;
        OutlineHost.Visible = enough && _outlineWanted && PageScroll.Visible && !SearchHost.Visible;
    }

    /// <summary>
    /// The heading label the parser drew for each of the page's headings, in order, or null where none matches. A
    /// <c>#</c> line inside a paragraph is part of the paragraph, so not every heading gets one.
    /// </summary>
    private Control?[] PairHeadings(IReadOnlyList<WGGuideHeading> headings)
    {
        var labels = new List<Label>();
        CollectHeadingLabels(PageBody, labels);

        var drawn = new List<(int Level, string Text)>(labels.Count);
        foreach (var label in labels)
        {
            var level = label.HasStyleClass(HeadingStyle1) ? 1 : label.HasStyleClass(HeadingStyle2) ? 2 : 3;
            drawn.Add((level, WGGuidePageText.Plain(label.Text ?? string.Empty)));
        }

        var pairs = WGGuidePageText.PairHeadings(headings, drawn);
        var targets = new Control?[headings.Count];
        for (var i = 0; i < pairs.Length; i++)
        {
            if (pairs[i] >= 0)
                targets[i] = labels[pairs[i]];
        }

        return targets;
    }

    private static void CollectHeadingLabels(Control control, List<Label> labels)
    {
        foreach (var child in control.Children)
        {
            if (child is Label label)
            {
                if (label.HasStyleClass(HeadingStyle1) || label.HasStyleClass(HeadingStyle2) || label.HasStyleClass(HeadingStyle3))
                    labels.Add(label);
                continue;
            }

            CollectHeadingLabels(child, labels);
        }
    }

    /// <summary>How far down the page's scrolled content a control sits, or null before layout.</summary>
    private float? PageOffset(Control target)
    {
        if (PageBody.Parent is not { } content || !target.VisibleInTree)
            return null;

        return target.GlobalPosition.Y - content.GlobalPosition.Y;
    }

    private bool ScrollToHeading(int index)
    {
        if (index < 0 || index >= _outlineTargets.Length || _outlineTargets[index] is not { } target)
            return false;

        if (PageOffset(target) is not { } offset)
            return false;

        PageScroll.VScroll = offset;
        UpdateOutlineMark();
        return true;
    }

    /// <summary>Marks the last heading at or above the top of the view.</summary>
    private void UpdateOutlineMark()
    {
        var current = -1;
        var top = PageScroll.VScroll + 8f;
        for (var i = 0; i < _outlineTargets.Length; i++)
        {
            if (_outlineTargets[i] is not { } target || PageOffset(target) is not { } offset)
                continue;

            if (offset > top)
                break;

            current = i;
        }

        if (current == _outlineCurrent)
            return;

        var previous = _outlineCurrent;
        _outlineCurrent = current;
        SetOutlineColor(previous, OutlineColor);
        SetOutlineColor(current, OutlineCurrentColor);
    }
}
