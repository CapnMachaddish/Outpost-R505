using System.Linq;
using Content.Shared._WG.Mentors;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary>
/// Waiting mentor applications as a list of cards, with a search, two filters and a sort. Review opens one in a
/// <see cref="MentorApplicationReviewWindow"/>, one window per application.
/// In the staff Mentors tab and, for staff and Senior Mentors, in the mentor window (D3).
/// </summary>
public sealed partial class MentorApplicationsControl : BoxContainer
{
    [Dependency] private IEntitySystemManager _systems = default!;

    private static readonly Color NeedsStaffColor = Color.FromHex("#7a2e2e");
    private static readonly Color ConcernColor = Color.FromHex("#7a5a1e");
    private static readonly Color CleanColor = Color.FromHex("#2e5e36");

    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly Button _needsStaff;
    private readonly Button _hasConcerns;
    private readonly OptionButton _sort = new();
    private readonly Label _count;
    private readonly RichTextLabel _result = new() { HorizontalExpand = true, Visible = false };
    private readonly BoxContainer _cards = MentorUi.Column(4);
    private readonly Label _empty;
    private readonly Dictionary<int, MentorApplicationReviewWindow> _windows = new();

    private List<MentorApplicationRow> _rows = new();

    /// <summary>Whether this viewer may approve and deny, as the server last said.</summary>
    private bool _canDecide;

    /// <summary>The application whose window sent the last review, to show the server's answer there.</summary>
    private int? _reviewing;

    private WGClientMentorPageSystem? _system;

    private enum SortOrder
    {
        Oldest,
        Newest,
        Hours,
    }

    public MentorApplicationsControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;

        _search.PlaceHolder = Loc.GetString("wg-mentor-review-search");
        _search.OnTextChanged += _ => Populate();

        _needsStaff = Filter("wg-mentor-review-needs-staff-label", "OpenRight");
        _hasConcerns = Filter("wg-mentor-review-has-concerns", "OpenLeft");
        var filters = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        filters.AddChild(_needsStaff);
        filters.AddChild(_hasConcerns);

        _sort.AddItem(Loc.GetString("wg-mentor-review-sort-oldest"), (int) SortOrder.Oldest);
        _sort.AddItem(Loc.GetString("wg-mentor-review-sort-newest"), (int) SortOrder.Newest);
        _sort.AddItem(Loc.GetString("wg-mentor-review-sort-hours"), (int) SortOrder.Hours);
        _sort.OnItemSelected += args =>
        {
            _sort.SelectId(args.Id);
            Populate();
        };

        var top = MentorUi.Row();
        top.SeparationOverride = 6;
        top.AddChild(_search);
        top.AddChild(filters);
        top.AddChild(_sort);

        _count = MentorUi.Note("");
        _empty = MentorUi.Note(Loc.GetString("wg-mentor-review-none"));
        var list = MentorUi.Column(4);
        list.AddChild(_cards);
        list.AddChild(_empty);

        var root = MentorUi.Column(4);
        root.VerticalExpand = true;
        root.Margin = new Thickness(4);
        root.AddChild(top);
        root.AddChild(_count);
        root.AddChild(_result);
        root.AddChild(MentorUi.Scroll(list));
        AddChild(MentorUi.Dark(root));

        Populate();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (!_systems.TryGetEntitySystem(out _system))
            return;

        _system.ApplicationsReceived += OnApplications;
        _system.StaffResult += OnResult;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
        {
            _system.ApplicationsReceived -= OnApplications;
            _system.StaffResult -= OnResult;
        }

        _system = null;
        foreach (var window in _windows.Values.ToList())
        {
            window.Close();
        }

        _windows.Clear();
    }

    public void Request()
    {
        _result.Visible = false;
        _system?.RequestStaff(MentorStaffView.Applications);
    }

    /// <summary>
    /// "N hours played · applied (date) · waiting (time)": for a card and the review window's header. The date is in
    /// the player's time zone.
    /// </summary>
    public static string Summary(MentorApplicationRow application)
    {
        var applied = DateTime.SpecifyKind(application.CreatedAt, DateTimeKind.Utc);
        var days = Math.Max(0, (int) (DateTime.UtcNow - applied).TotalDays);
        return Loc.GetString("wg-mentor-review-summary",
            ("hours", application.Hours), ("date", MentoringWindow.Local(application.CreatedAt)), ("days", days));
    }

    /// <summary>The concerns a card counts: each one listed, and admin notes the viewer can't read as one more.</summary>
    private static int ConcernCount(MentorApplicationRow application)
    {
        return application.Concerns.Count + (application.NotesHidden ? 1 : 0);
    }

    /// <summary>A filter toggle as wide as its label; the search box beside it is what gives way.</summary>
    private static Button Filter(string key, string style)
    {
        var button = MentorUi.Toggle(Loc.GetString(key), style);
        button.HorizontalExpand = false;
        return button;
    }

    private void OnResult(MentorStaffResultKind kind, string message)
    {
        if (kind != MentorStaffResultKind.Review)
            return;

        _result.SetMessage(FormattedMessage.FromUnformatted(message), Color.Khaki);
        _result.Visible = true;
        if (_reviewing is { } id && _windows.TryGetValue(id, out var window))
            window.SetResult(message);
    }

    private void OnApplications(WGMentorStaffApplicationsEvent ev)
    {
        _rows = ev.Rows;
        _canDecide = ev.CanDecide;

        // A window whose application was decided or withdrawn closes; the rest take the latest row.
        foreach (var (id, window) in _windows.ToList())
        {
            if (_rows.FirstOrDefault(r => r.Id == id) is { } row)
                window.SetApplication(row, _canDecide);
            else
                window.Close();
        }

        Populate();
    }

    private void Populate()
    {
        var search = _search.Text.Trim();
        var shown = _rows.Where(r => Matches(r, search) && PassesFilters(r));
        shown = (SortOrder) _sort.SelectedId switch
        {
            SortOrder.Newest => shown.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id),
            SortOrder.Hours => shown.OrderByDescending(r => r.Hours).ThenBy(r => r.Id),
            _ => shown.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id),
        };

        _cards.RemoveAllChildren();
        foreach (var application in shown)
        {
            _cards.AddChild(Card(application));
        }

        _count.Text = Loc.GetString("wg-mentor-review-count", ("count", _rows.Count));
        _empty.Text = Loc.GetString(_rows.Count == 0 ? "wg-mentor-review-none" : "wg-mentor-review-filtered");
        _empty.Visible = _cards.ChildCount == 0;
    }

    /// <summary>A name containing the search, or a number: "#12" matches #12, #120 and so on, a bare "12" only #12.</summary>
    private static bool Matches(MentorApplicationRow application, string search)
    {
        if (search.Length == 0)
            return true;

        var number = Loc.GetString("wg-mentor-review-number", ("id", application.Id));
        if (search.StartsWith('#'))
            return number.StartsWith(search, StringComparison.Ordinal);

        return application.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
               || application.Id.ToString() == search;
    }

    /// <summary>With no filter on, every application; with one or both, those that match any of them.</summary>
    private bool PassesFilters(MentorApplicationRow application)
    {
        if (!_needsStaff.Pressed && !_hasConcerns.Pressed)
            return true;

        return _needsStaff.Pressed && application.NeedsStaff
               || _hasConcerns.Pressed && ConcernCount(application) > 0;
    }

    /// <summary>One application: name, number and badges, the summary line, the first answer's first line, Review.</summary>
    private Control Card(MentorApplicationRow application)
    {
        var name = new Label
        {
            StyleClasses = { "LabelHeading" },
            ClipText = true,
            HorizontalExpand = true,
            MouseFilter = MouseFilterMode.Stop,
        };
        MentorUi.SetLine(name, application.Name);

        var title = MentorUi.Row();
        title.SeparationOverride = 6;
        title.AddChild(name);
        title.AddChild(new Label
        {
            Text = Loc.GetString("wg-mentor-review-number", ("id", application.Id)),
            StyleClasses = { "LabelSubText" },
            VerticalAlignment = VAlignment.Center,
        });

        var concerns = ConcernCount(application);
        if (application.NeedsStaff)
            title.AddChild(Badge(Loc.GetString("wg-mentor-review-needs-staff-label"), NeedsStaffColor));
        if (concerns > 0)
            title.AddChild(Badge(Loc.GetString("wg-mentor-review-concerns", ("count", concerns)), ConcernColor));
        if (!application.NeedsStaff && concerns == 0)
            title.AddChild(Badge(Loc.GetString("wg-mentor-review-clean"), CleanColor));

        var summary = MentorUi.Line(sub: true);
        MentorUi.SetLine(summary, Summary(application));

        var answer = MentorUi.Line();
        answer.FontColorOverride = Color.Gray;
        MentorUi.SetLine(answer, FirstLine(application));

        var info = MentorUi.Column();
        info.AddChild(title);
        info.AddChild(summary);
        info.AddChild(answer);

        var review = new Button
        {
            Text = Loc.GetString("wg-mentor-review-open"),
            StyleClasses = { "OpenBoth" },
            VerticalAlignment = VAlignment.Center,
        };
        var id = application.Id;
        review.OnPressed += _ => OpenReview(id);

        var row = MentorUi.Row();
        row.SeparationOverride = 8;
        row.AddChild(info);
        row.AddChild(review);

        return new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = MentorUi.ChatBackground,
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 6,
                ContentMarginBottomOverride = 6,
            },
            Children = { row },
        };
    }

    /// <summary>A short coloured tag beside a card's name.</summary>
    private static Control Badge(string text, Color color)
    {
        return new PanelContainer
        {
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = color,
                ContentMarginLeftOverride = 6,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 1,
                ContentMarginBottomOverride = 1,
            },
            Children =
            {
                new Label { Text = text, StyleClasses = { "LabelSubText" }, FontColorOverride = Color.White },
            },
        };
    }

    /// <summary>The first line of the answer to the first question, or "No answer.".</summary>
    private static string FirstLine(MentorApplicationRow application)
    {
        if (!application.Answers.TryGetValue(MentorForm.Questions[0], out var answer) || answer.Trim().Length == 0)
            return Loc.GetString("wg-mentor-review-no-answer");

        var text = answer.Trim();
        var end = text.IndexOfAny(new[] { '\r', '\n' });
        return end >= 0 ? text[..end].Trim() : text;
    }

    /// <summary>Opens the application's review window, or brings it to the front if it's open already.</summary>
    private void OpenReview(int id)
    {
        if (_windows.TryGetValue(id, out var open))
        {
            open.MoveToFront();
            return;
        }

        if (_rows.FirstOrDefault(r => r.Id == id) is not { } application)
            return;

        var window = new MentorApplicationReviewWindow(application, _canDecide);
        window.ReviewPressed += (approve, reason, days) =>
        {
            _reviewing = id;
            _system?.Review(id, approve, reason, days);
        };
        window.OnClose += () =>
        {
            if (_windows.TryGetValue(id, out var current) && current == window)
                _windows.Remove(id);
        };
        _windows[id] = window;
        window.OpenCentered();
    }
}
