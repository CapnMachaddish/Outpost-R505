using System.Linq;
using System.Numerics;
using Content.Client._WG.Guidebook.Editing;
using Content.Client.Guidebook;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// Reviews suggested page edits: the pending and stale ones on the left; for the one picked, the page as it is and as
/// suggested side by side, the line-by-line difference of their markup under them, and Approve and Reject with a note.
/// </summary>
public sealed partial class WGGuideReviewWindow : FancyWindow
{
    [Dependency] private DocumentParsingManager _parsing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityManager _entMan = default!;

    private static readonly Color RemovedColor = Color.FromHex("#E06C6C");
    private static readonly Color AddedColor = Color.FromHex("#6CC77A");
    private static readonly Color SameColor = Color.FromHex("#8A8F99");

    /// <summary>Unchanged lines kept around each change in the diff.</summary>
    private const int DiffContext = 2;

    private readonly WGGuideEditClientSystem _edits;
    private readonly WGGuidebookPages _pages;
    private readonly Func<GuideEntry, string, string> _filter;

    private readonly BoxContainer _list;
    private readonly Label _empty;
    private readonly Label _heading;
    private readonly Label _staleNote;
    private readonly BoxContainer _current;
    private readonly BoxContainer _suggested;
    private readonly RichTextLabel _diff;
    private readonly LineEdit _note;
    private readonly Button _approve;
    private readonly Button _reject;
    private readonly Label _status;

    private readonly Dictionary<int, Button> _rows = new();
    private WGGuideReviewRevisionEvent? _open;
    private bool _waiting;

    /// <summary>
    /// <paramref name="filter"/> rewrites a page's document markup before it is drawn, as the book's text filters do for
    /// that entry.
    /// </summary>
    public WGGuideReviewWindow(Func<GuideEntry, string, string> filter)
    {
        IoCManager.InjectDependencies(this);
        _edits = _entMan.System<WGGuideEditClientSystem>();
        _pages = _entMan.System<WGGuidebookPages>();
        _filter = filter;

        Title = Loc.GetString("wg-guidebook-review-title");
        SetSize = new Vector2(1300, 800);
        MinSize = new Vector2(800, 460);
        Resizable = true;

        _list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        _empty = new Label { Text = Loc.GetString("wg-guidebook-review-loading"), FontColorOverride = Color.DarkGray, Margin = new Thickness(4) };
        _heading = new Label { Text = Loc.GetString("wg-guidebook-review-pick"), ClipText = true, HorizontalExpand = true };
        _staleNote = new Label
        {
            Text = Loc.GetString("wg-guidebook-review-stale"),
            FontColorOverride = StyleNano.DangerousRedFore,
            Visible = false,
        };
        _current = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, Margin = new Thickness(5) };
        _suggested = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, Margin = new Thickness(5) };
        _diff = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(4) };
        _note = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("wg-guidebook-review-note-placeholder") };
        _approve = new Button { Text = Loc.GetString("wg-guidebook-review-approve"), Disabled = true };
        _reject = new Button { Text = Loc.GetString("wg-guidebook-review-reject"), Disabled = true };
        _status = new Label { ClipText = true, FontColorOverride = Color.DarkGray };

        _approve.OnPressed += _ => Decide(true);
        _reject.OnPressed += _ => Decide(false);

        var previews = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            VerticalExpand = true,
            SizeFlagsStretchRatio = 3,
            SeparationOverride = 6,
            Children =
            {
                Column("wg-guidebook-review-current", _current),
                Column("wg-guidebook-review-suggested", _suggested),
            },
        };

        var detail = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SizeFlagsStretchRatio = 3,
            Children =
            {
                _heading,
                _staleNote,
                previews,
                new Label { Text = Loc.GetString("wg-guidebook-review-diff"), StyleClasses = { StyleNano.StyleClassLabelSubText } },
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    SizeFlagsStretchRatio = 2,
                    Children = { _diff },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    HorizontalExpand = true,
                    SeparationOverride = 6,
                    Children = { _note, _reject, _approve },
                },
                _status,
            },
        };

        var listSide = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            MinWidth = 260,
            VerticalExpand = true,
            Children =
            {
                _empty,
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    Children = { _list },
                },
            },
        };

        ContentsContainer.AddChild(new SplitContainer
        {
            Orientation = SplitContainer.SplitOrientation.Horizontal,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(4),
            Children = { listSide, detail },
        });

        _edits.ReviewListReceived += OnList;
        _edits.ReviewRevisionReceived += OnRevision;
        _edits.ReviewResult += OnResult;
        OnClose += OnReviewClosed;

        _edits.RequestReviewList();
    }

    private static BoxContainer Column(string header, BoxContainer body)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children =
            {
                new Label { Text = Loc.GetString(header), StyleClasses = { StyleNano.StyleClassLabelSubText } },
                new PanelContainer
                {
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    StyleClasses = { StyleNano.StyleClassChatSubPanel },
                    Children =
                    {
                        new ScrollContainer
                        {
                            HScrollEnabled = false,
                            HorizontalExpand = true,
                            VerticalExpand = true,
                            Children = { body },
                        },
                    },
                },
            },
        };
    }

    private void OnList(WGGuideReviewListEvent ev)
    {
        _list.RemoveAllChildren();
        _rows.Clear();
        _empty.Text = Loc.GetString("wg-guidebook-review-empty");
        _empty.Visible = ev.Entries.Count == 0;

        var now = DateTime.UtcNow;
        foreach (var entry in ev.Entries)
        {
            var picked = entry;
            var age = now - DateTime.SpecifyKind(entry.Created, DateTimeKind.Utc);
            var text = Loc.GetString("wg-guidebook-review-row",
                ("page", PageTitle(entry.Page)),
                ("author", entry.Author),
                ("age", Age(age)),
                ("stale", entry.Status == WGGuideRevisionStatusIds.Stale ? "yes" : "no"));

            var button = new Button
            {
                Text = text,
                ToolTip = entry.Summary,
                HorizontalExpand = true,
                ClipText = true,
                ToggleMode = true,
                Pressed = _open?.Id == entry.Id,
            };
            button.OnPressed += _ => Open(picked);
            _rows[entry.Id] = button;
            _list.AddChild(button);

            _list.AddChild(new Label
            {
                Text = entry.Summary,
                ClipText = true,
                FontColorOverride = Color.DarkGray,
                Margin = new Thickness(8, 0, 0, 4),
            });
        }
    }

    private void Open(WGGuideReviewEntry entry)
    {
        foreach (var button in _rows.Values)
        {
            button.Pressed = false;
        }

        _status.Text = Loc.GetString("wg-guidebook-review-opening");
        _edits.RequestReview(entry.Id, entry.Page);
    }

    private void OnRevision(WGGuideReviewRevisionEvent ev)
    {
        _open = ev;
        _waiting = false;
        _note.Text = string.Empty;
        _status.Text = string.Empty;
        _heading.Text = Loc.GetString("wg-guidebook-review-heading",
            ("page", PageTitle(ev.Page)), ("author", ev.Author), ("summary", ev.Summary));
        _staleNote.Visible = ev.Stale;

        // The diff is of the stored text (Markdown for a .md page); both previews go through the transpiler.
        GuideEntryPrototype? entry = _proto.TryIndex<GuideEntryPrototype>(ev.Page, out var found) ? found : null;
        var current = entry != null ? _pages.Get(entry).Stored : string.Empty;
        Draw(_current, entry, current);
        Draw(_suggested, entry, ev.Text);
        ShowDiff(current, ev.Text);

        _approve.Disabled = ev.Stale;
        _approve.ToolTip = ev.Stale ? Loc.GetString("wg-guidebook-review-stale") : null;
        _reject.Disabled = false;

        foreach (var (id, button) in _rows)
        {
            button.Pressed = id == ev.Id;
        }
    }

    /// <summary>Draws a page's stored text as the book would: turned into document markup, filtered, then parsed.</summary>
    private void Draw(BoxContainer target, GuideEntry? entry, string stored)
    {
        WGGuidePageControls.DeleteEmbeddedEntities(target, _entMan);
        target.RemoveAllChildren();

        if (entry == null || stored.Length == 0)
            return;

        _parsing.TryAddMarkup(target, _filter(entry, WGGuidePageSource.ToMarkup(stored, entry.Text)));
    }

    /// <summary>The stored text's changed lines, a few unchanged ones around each, removed in red and added in green.</summary>
    private void ShowDiff(string before, string after)
    {
        var lines = WGGuideLineDiff.Diff(before, after);
        var keep = new bool[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind == WGGuideDiffKind.Same)
                continue;

            for (var j = Math.Max(0, i - DiffContext); j <= Math.Min(lines.Count - 1, i + DiffContext); j++)
            {
                keep[j] = true;
            }
        }

        var message = new FormattedMessage();
        var skipped = false;
        var any = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (!keep[i])
            {
                skipped = true;
                continue;
            }

            if (skipped && any)
            {
                message.PushColor(SameColor);
                message.AddText("…");
                message.Pop();
                message.PushNewline();
            }

            skipped = false;
            any = true;
            var (color, mark) = lines[i].Kind switch
            {
                WGGuideDiffKind.Removed => (RemovedColor, "- "),
                WGGuideDiffKind.Added => (AddedColor, "+ "),
                _ => (SameColor, "  "),
            };
            message.PushColor(color);
            message.AddText(string.Concat(mark, lines[i].Text));
            message.Pop();
            message.PushNewline();
        }

        if (!any)
            message.AddText(Loc.GetString("wg-guidebook-review-no-diff"));

        _diff.SetMessage(message);
    }

    private void Decide(bool approve)
    {
        if (_open is not { } open || _waiting)
            return;

        _waiting = true;
        _approve.Disabled = true;
        _reject.Disabled = true;
        _status.Text = Loc.GetString("wg-guidebook-review-sending");
        _edits.Decide(open.Id, approve, _note.Text.Trim());
    }

    private void OnResult(WGGuideReviewResultEvent ev)
    {
        if (_open is not { } open || ev.Id != open.Id)
            return;

        _waiting = false;
        if (ev.Error != null)
        {
            _status.Text = Loc.GetString(ev.Error);
            _approve.Disabled = open.Stale || ev.Error == "wg-guidebook-review-error-stale";
            _reject.Disabled = false;
            _edits.RequestReviewList();
            return;
        }

        _status.Text = Loc.GetString(ev.Approve ? "wg-guidebook-review-approved" : "wg-guidebook-review-rejected");
        _open = null;
        _heading.Text = Loc.GetString("wg-guidebook-review-pick");
        _staleNote.Visible = false;
        Draw(_current, null, string.Empty);
        Draw(_suggested, null, string.Empty);
        _diff.SetMessage(FormattedMessage.Empty);
        _edits.RequestReviewList();
    }

    private string PageTitle(string page)
    {
        return _proto.TryIndex<GuideEntryPrototype>(page, out var entry) ? Loc.GetString(entry.Name) : page;
    }

    private static string Age(TimeSpan age)
    {
        if (age.TotalHours < 1)
            return Loc.GetString("wg-guidebook-review-age-minutes", ("count", Math.Max(1, (int) age.TotalMinutes)));

        return age.TotalDays < 1
            ? Loc.GetString("wg-guidebook-review-age-hours", ("count", (int) age.TotalHours))
            : Loc.GetString("wg-guidebook-review-age-days", ("count", (int) age.TotalDays));
    }

    private void OnReviewClosed()
    {
        _edits.ReviewListReceived -= OnList;
        _edits.ReviewRevisionReceived -= OnRevision;
        _edits.ReviewResult -= OnResult;
        Draw(_current, null, string.Empty);
        Draw(_suggested, null, string.Empty);
    }
}
