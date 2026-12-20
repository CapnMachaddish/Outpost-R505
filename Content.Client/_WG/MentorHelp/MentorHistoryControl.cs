using System.Linq;
using Content.Client._WG.Mentors;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.MentorHelp;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// The History tab of the Mentor Help window, laid out like the queue: past tickets on the left, newest first, with a
/// search by number, name or words in the messages and Load More; the picked ticket's conversation in the middle; its
/// details on the right. The server decides which tickets the reader may see and how they are named.
/// </summary>
public sealed partial class MentorHistoryControl : BoxContainer
{
    [Dependency] private IEntitySystemManager _systems = default!;

    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly BoxContainer _list = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly Button _more = new() { HorizontalExpand = true, Visible = false };
    private readonly Label _status = new() { StyleClasses = { "LabelSubText" }, ClipText = true, Margin = new Thickness(4, 2) };
    private readonly RichTextLabel _pickHint = new() { VerticalExpand = true, Margin = new Thickness(8) };
    private readonly MentorChatView _chat = new(readerIsAsker: false) { Visible = false };
    private readonly ScrollContainer _side;
    private readonly Label _title = Line();
    private readonly Label _asker = Line();
    private readonly Label _mentor = Line();
    private readonly Label _closed = Line();
    private readonly Label _rating = Line(sub: true);
    private readonly Label _topic = Line(sub: true);

    private readonly List<MentorHelpHistoryRow> _rows = new();

    /// <summary>The search the list shows, and the one asked for last; a page for any other is out of date.</summary>
    private string _shown = string.Empty;
    private string? _asked;

    private int? _selected;
    private bool _loaded;
    private WGClientMentorHelpHistorySystem? _system;

    public MentorHistoryControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;
        Margin = new Thickness(4);

        // The list on the left: the search, the tickets, then Load More under them.
        var left = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4, MinWidth = 240 };
        var searchRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 0 };
        _search.PlaceHolder = Loc.GetString("wg-mhelp-history-search");
        _search.ToolTip = Loc.GetString("wg-mhelp-history-search-tooltip", ("letters", MentorHelpHistoryLimits.MinTextSearch));
        _search.OnTextEntered += _ => Search();
        searchRow.AddChild(_search);
        var go = new Button { Text = Loc.GetString("wg-mhelp-history-search-button"), StyleClasses = { "OpenLeft" } };
        go.OnPressed += _ => Search();
        searchRow.AddChild(go);
        left.AddChild(searchRow);

        _more.Text = Loc.GetString("wg-mhelp-history-load-more");
        _more.OnPressed += _ => LoadMore();
        left.AddChild(new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    SeparationOverride = 4,
                    Children = { _list, _more },
                },
            },
        });
        left.AddChild(_status);

        // The middle: the conversation.
        var middle = new BoxContainer { Orientation = LayoutOrientation.Vertical, MinWidth = 260, Margin = new Thickness(4, 0) };
        _pickHint.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-mhelp-history-pick")), Color.Gray);
        middle.AddChild(_pickHint);
        middle.AddChild(_chat);

        // The right: the picked ticket's details.
        var column = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(6, 0, 4, 4),
            SeparationOverride = 2,
        };
        column.AddChild(new Label
        {
            Text = Loc.GetString("wg-mhelp-section-question"),
            StyleClasses = { "LabelHeading" },
            ClipText = true,
        });
        foreach (var line in new[] { _title, _asker, _mentor, _closed, _rating, _topic })
        {
            column.AddChild(line);
        }

        _side = new ScrollContainer
        {
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            MinWidth = 240,
            VerticalExpand = true,
            Visible = false,
            Children = { column },
        };

        AddChild(new MentorColumns(left, middle, _side) { HorizontalExpand = true, VerticalExpand = true });
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (!_systems.TryGetEntitySystem(out _system))
            return;

        _system.PageReceived += OnPage;
        _system.TranscriptReceived += OnTranscript;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
        {
            _system.PageReceived -= OnPage;
            _system.TranscriptReceived -= OnTranscript;
        }

        _system = null;
    }

    /// <summary>Loads the latest tickets the first time the tab is shown; after that the list stays until a new search.</summary>
    public void Request()
    {
        if (!_loaded)
            Search();
    }

    private void Search()
    {
        if (_system == null)
            return;

        var text = _search.Text.Trim();
        _asked = text.Length > MentorHelpHistoryLimits.MaxSearchLength ? text[..MentorHelpHistoryLimits.MaxSearchLength] : text;
        _loaded = true;
        _status.Text = Loc.GetString("wg-mhelp-history-searching");
        _system.Search(_asked, 0);
    }

    private void LoadMore()
    {
        if (_system == null || _rows.Count == 0)
            return;

        _asked = _shown;
        _more.Disabled = true;
        _system.Search(_shown, _rows[^1].Id);
    }

    private void OnPage(WGMentorHelpHistoryEvent ev)
    {
        if (ev.Search != _asked)
            return;

        if (ev.Before == 0)
        {
            _rows.Clear();
            _shown = ev.Search;
        }
        else if (_rows.Count == 0 || ev.Before != _rows[^1].Id)
        {
            return;
        }

        _rows.AddRange(ev.Rows);
        _more.Visible = ev.More;
        _more.Disabled = false;
        _status.Text = _rows.Count == 0 ? Loc.GetString("wg-mhelp-history-empty") : string.Empty;
        FillList();
    }

    private void OnTranscript(WGMentorHelpHistoryTranscriptEvent ev)
    {
        if (ev.Id != _selected)
            return;

        _chat.SetLines(ev.Id, ev.Lines);
        _chat.Visible = true;
    }

    private void FillList()
    {
        _list.RemoveAllChildren();
        foreach (var row in _rows)
        {
            _list.AddChild(Row(row));
        }
    }

    /// <summary>One ticket in the list: number and asker, then when, who answered, how it closed and the rating.</summary>
    private Control Row(MentorHelpHistoryRow row)
    {
        var entry = new ContainerButton
        {
            ToggleMode = true,
            Pressed = row.Id == _selected,
            HorizontalExpand = true,
        };
        entry.AddStyleClass(ListContainer.StyleClassListContainerButton);

        var details = Details(row);
        entry.ToolTip = details;
        var text = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 0, Margin = new Thickness(6, 2) };
        text.AddChild(new Label
        {
            Text = $"{Loc.GetString("wg-mhelp-number", ("id", row.Id))} {Asker(row)}",
            ClipText = true,
            FontColorOverride = row.Closed ? null : Color.FromHex("#ffe08a"),
        });
        text.AddChild(new Label { Text = details, ClipText = true, StyleClasses = { "LabelSubText" } });
        entry.AddChild(text);

        var id = row.Id;
        entry.OnPressed += _ => Pick(id);
        return entry;
    }

    private void Pick(int id)
    {
        if (_rows.FirstOrDefault(r => r.Id == id) is not { } row)
            return;

        if (_selected != id)
        {
            _selected = id;
            _chat.Clear();
            _chat.Visible = false;
            _system?.RequestTranscript(id);
        }

        FillList();
        _pickHint.Visible = false;
        _side.Visible = true;
        SetLine(_title, Loc.GetString("wg-mhelp-history-title", ("id", row.Id), ("date", MentoringWindow.Local(row.OpenedAt))));
        SetLine(_asker, Loc.GetString("wg-mhelp-history-asker", ("asker", Asker(row))));
        SetLine(_mentor, row.Mentor != null
            ? Loc.GetString("wg-mhelp-history-mentor", ("mentor", row.Mentor))
            : Loc.GetString("wg-mhelp-history-nobody"));
        SetLine(_closed, row.Closed
            ? Loc.GetString("wg-mhelp-history-closed", ("reason", Reason(row)))
            : Loc.GetString("wg-mhelp-history-open"));
        SetLine(_rating, Loc.GetString(row.Rating switch
        {
            > 0 => "wg-mhelp-history-helpful",
            < 0 => "wg-mhelp-history-unhelpful",
            _ => "wg-mhelp-history-unrated",
        }));
        _topic.Visible = row.Topic != null;
        if (row.Topic != null)
            SetLine(_topic, Loc.GetString("wg-mhelp-history-topic", ("topic", Loc.GetString($"wg-mhelp-topic-{row.Topic}"))));
    }

    /// <summary>The row's second line: when, who answered, how it closed, and the rating if it has one.</summary>
    private static string Details(MentorHelpHistoryRow row)
    {
        var parts = new List<string>
        {
            MentoringWindow.Local(row.OpenedAt),
            row.Mentor ?? Loc.GetString("wg-mhelp-history-nobody"),
            row.Closed ? Reason(row) : Loc.GetString("wg-mhelp-history-open"),
        };

        if (row.Rating is { } rating)
            parts.Add(Loc.GetString(rating > 0 ? "wg-mhelp-history-helpful" : "wg-mhelp-history-unhelpful"));

        return string.Join(Loc.GetString("wg-mhelp-tag-separator"), parts);
    }

    private static string Asker(MentorHelpHistoryRow row)
    {
        if (row.Mine)
            return Loc.GetString("wg-mhelp-queue-mine");

        return row.AskerUsername != null
            ? Loc.GetString("wg-mhelp-asker-with-username", ("asker", row.Asker), ("username", row.AskerUsername))
            : row.Asker;
    }

    private static string Reason(MentorHelpHistoryRow row)
    {
        return row.CloseReason is { } reason
            ? Loc.GetString($"wg-mhelp-close-reason-{reason.ToString().ToLowerInvariant()}")
            : Loc.GetString("wg-mhelp-state-closed");
    }

    private static Label Line(bool sub = false)
    {
        var label = new Label { ClipText = true, HorizontalExpand = true, MouseFilter = MouseFilterMode.Stop };
        if (sub)
            label.AddStyleClass("LabelSubText");

        return label;
    }

    /// <summary>Sets a clipped line and puts the whole text in its tooltip.</summary>
    private static void SetLine(Label label, string text)
    {
        label.Text = text;
        label.ToolTip = text;
    }
}
