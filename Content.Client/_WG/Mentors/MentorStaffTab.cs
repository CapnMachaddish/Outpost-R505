using System.Linq;
using System.Numerics;
using Content.Client._WG.AHelpTickets;
using Content.Client._WG.MentorHelp;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Administration.Managers;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Mentors;
using Content.Shared.Administration;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Mentors;

/// <summary>
/// The Mentors tab in the admin menu, in the staff ticket panel's layout: the roster with grant, revoke, tier,
/// restore and notes; pending applications; stored tickets with their transcripts; and the leaderboard.
/// </summary>
public sealed partial class MentorStaffTab : Control
{
    [Dependency] private IClientAdminManager _adminManager = default!;
    [Dependency] private IEntitySystemManager _systems = default!;

    private const int RosterTab = 0;
    private const int ApplicationsTab = 1;
    private const int TicketsTab = 2;

    private static readonly MentorTier[] Tiers = { MentorTier.Trainee, MentorTier.Mentor, MentorTier.Senior };

    private readonly TabContainer _tabs = new() { VerticalExpand = true, HorizontalExpand = true };
    private readonly Label _result = MentorUi.Line();

    // Roster: the list.
    private readonly LineEdit _rosterSearch = new() { HorizontalExpand = true };
    private readonly Button _showActive;
    private readonly Button _showInactive;
    private readonly Button _showSuspended;
    private readonly Button _showFormer;
    private readonly Button _onlineOnly;
    private readonly Button _onDutyOnly;
    private readonly ListContainer _rosterList = new() { Toggle = true, Group = true, VerticalExpand = true };
    private readonly Label _rosterEmpty = MentorUi.Note("");

    // Roster: the selected mentor's record.
    private readonly Label _recordPlaceholder;
    private readonly PanelContainer _recordPanel;
    private readonly BoxContainer _record = MentorUi.Column(4);

    // Roster: the actions, for staff with Moderator; others see why they're missing.
    private readonly BoxContainer _actionsBox = MentorUi.Column();
    private readonly Label _noModerator;
    private readonly Label _mentorName = MentorUi.Line();
    private readonly Label _mentorState = MentorUi.Line(sub: true);
    private readonly OptionButton _tier = new() { HorizontalExpand = true };
    private readonly LineEdit _reason = new() { HorizontalExpand = true };
    private readonly LineEdit _notes = new() { HorizontalExpand = true };
    private readonly Button _changeTier;
    private readonly Button _restore;
    private readonly WGWarnButton _revoke;
    private readonly Button _saveNotes;
    private readonly LineEdit _grantName = new() { HorizontalExpand = true };
    private readonly OptionButton _grantTier = new() { HorizontalExpand = true };
    private readonly Button _grant;

    private List<MentorRosterRow> _roster = new();
    private NetUserId? _selectedMentor;

    /// <summary>The selected mentor's history, which comes on its own after they're picked.</summary>
    private List<MentorHistoryLine>? _history;

    /// <summary>The admin menu's size before this tab grew it, put back when the tab is left.</summary>
    private Vector2? _sizeBefore;

    // Tickets.
    private readonly LineEdit _ticketSearch = new() { HorizontalExpand = true };
    private readonly ListContainer _ticketList = new() { Toggle = true, Group = true, VerticalExpand = true };
    private readonly Label _ticketEmpty;
    private readonly Label _transcriptPlaceholder;
    private readonly PanelContainer _transcriptPanel;
    private readonly BoxContainer _transcript = MentorUi.Column(6);
    private readonly Label _ticketTitle = MentorUi.Line();
    private readonly Label _ticketAsker = MentorUi.Line(sub: true);
    private readonly Label _ticketMentor = MentorUi.Line(sub: true);
    private readonly Label _ticketClosed = MentorUi.Line(sub: true);
    private readonly Label _ticketRating = MentorUi.Line(sub: true);
    private readonly Button _playerTickets;
    private readonly Button _mentorTickets;

    private List<MentorTicketRow> _tickets = new();
    private int? _selectedTicket;

    private readonly MentorApplicationsControl _applications = new() { VerticalExpand = true };
    private readonly MentorBoardControl _board = new() { VerticalExpand = true };

    private WGClientMentorPageSystem? _system;

    public MentorStaffTab()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(620, 420);

        _showActive = MentorUi.Toggle(Loc.GetString("wg-mentor-roster-active"), "OpenRight", pressed: true);
        _showInactive = MentorUi.Toggle(Loc.GetString("wg-mentor-roster-inactive"), "OpenBoth", pressed: true);
        _showSuspended = MentorUi.Toggle(Loc.GetString("wg-mentor-roster-suspended"), "OpenBoth", pressed: true);
        _showFormer = MentorUi.Toggle(Loc.GetString("wg-mentor-roster-former"), "OpenLeft");
        _onlineOnly = MentorUi.Toggle(Loc.GetString("wg-mentor-tab-online-filter"), "OpenRight");
        _onDutyOnly = MentorUi.Toggle(Loc.GetString("wg-mentor-tab-on-duty-filter"), "OpenLeft");

        _recordPlaceholder = MentorUi.Note(Loc.GetString("wg-mentor-roster-none-selected"), centered: true);
        _record.Margin = new Thickness(8, 6);
        _recordPanel = MentorUi.ContentPanel(MentorUi.Scroll(_record));

        _changeTier = MentorUi.Action(Loc.GetString("wg-mentor-tab-tier"));
        _restore = MentorUi.Action(Loc.GetString("wg-mentor-tab-restore"));
        _revoke = MentorUi.Confirm(Loc.GetString("wg-mentor-tab-revoke"), Loc.GetString("wg-mentor-tab-revoke-warning"));
        _saveNotes = MentorUi.Action(Loc.GetString("wg-mentor-tab-save-notes"));
        _grant = MentorUi.Action(Loc.GetString("wg-mentor-tab-grant"));
        _noModerator = MentorUi.Note(Loc.GetString("wg-mentor-tab-no-moderator"));

        _ticketEmpty = MentorUi.Note(Loc.GetString("wg-mentor-tab-tickets-empty"));
        _transcriptPlaceholder = MentorUi.Note(Loc.GetString("wg-mentor-tab-transcript-none"), centered: true);
        _transcript.Margin = new Thickness(4);
        _transcriptPanel = MentorUi.ContentPanel(MentorUi.Scroll(_transcript));
        _playerTickets = MentorUi.Action(Loc.GetString("wg-mentor-tab-ticket-player-tickets"));
        _mentorTickets = MentorUi.Action(Loc.GetString("wg-mentor-tab-ticket-mentor-tickets"));

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 4,
        };
        _result.FontColorOverride = Color.Khaki;
        root.AddChild(_tabs);
        root.AddChild(_result);
        AddChild(root);

        _tabs.AddChild(BuildRoster());
        _tabs.AddChild(_applications);
        _tabs.AddChild(BuildTickets());
        _tabs.AddChild(_board);
        _tabs.SetTabTitle(RosterTab, Loc.GetString("wg-mentor-tab-roster"));
        _tabs.SetTabTitle(ApplicationsTab, Loc.GetString("wg-mentor-tab-applications"));
        _tabs.SetTabTitle(TicketsTab, Loc.GetString("wg-mentor-tab-tickets"));
        _tabs.SetTabTitle(3, Loc.GetString("wg-mentor-tab-stats"));
        _tabs.OnTabChanged += _ =>
        {
            MentorUi.SetLine(_result, "");
            // The applications list shows its own results.
            _result.Visible = _tabs.CurrentTab != ApplicationsTab;
            Request();
        };

        ShowMentor();
        ShowTicket();
    }

    #region Roster

    private Control BuildRoster()
    {
        // Left: search, filters and the list.
        _rosterSearch.PlaceHolder = Loc.GetString("wg-mentor-roster-search");
        _rosterSearch.OnTextChanged += _ => PopulateRoster();
        var states = MentorUi.Row();
        states.AddChild(_showActive);
        states.AddChild(_showInactive);
        states.AddChild(_showSuspended);
        states.AddChild(_showFormer);
        var presence = MentorUi.Row();
        presence.AddChild(_onlineOnly);
        presence.AddChild(_onDutyOnly);
        foreach (var filter in new[] { _showActive, _showInactive, _showSuspended, _showFormer, _onlineOnly, _onDutyOnly })
        {
            // Four to a row in a narrow column: each takes an even share and clips, with its whole label on hover.
            filter.HorizontalExpand = true;
            filter.ClipText = true;
            filter.ToolTip = filter.Text;
            filter.OnToggled += _ => PopulateRoster();
        }

        _rosterList.GenerateItem = GenerateMentorRow;
        _rosterList.ItemPressed = (_, data) =>
        {
            if (data is MentorRosterRowData row)
                SelectMentor(row.User);
        };

        var left = MentorUi.Column(4);
        left.MinWidth = 250;
        left.SizeFlagsStretchRatio = 1;
        left.VerticalExpand = true;
        left.AddChild(_rosterSearch);
        left.AddChild(states);
        left.AddChild(presence);
        left.AddChild(_rosterList);
        left.AddChild(_rosterEmpty);

        // Middle: the record.
        var middle = MentorUi.Column();
        middle.MinWidth = 300;
        middle.SizeFlagsStretchRatio = 2;
        middle.VerticalExpand = true;
        middle.Margin = new Thickness(4, 0);
        middle.AddChild(_recordPlaceholder);
        middle.AddChild(_recordPanel);

        // Right: the actions on the selected mentor, then a grant by name.
        foreach (var tier in Tiers)
        {
            _tier.AddItem(MentoringWindow.TierName(tier), (int) tier);
            _grantTier.AddItem(MentoringWindow.TierName(tier), (int) tier);
        }

        _tier.OnItemSelected += args =>
        {
            _tier.SelectId(args.Id);
            UpdateMentorActions();
        };
        _grantTier.OnItemSelected += args => _grantTier.SelectId(args.Id);
        _reason.PlaceHolder = Loc.GetString("wg-mentor-tab-reason");
        _reason.OnTextChanged += _ => UpdateMentorActions();
        _notes.PlaceHolder = Loc.GetString("wg-mentor-tab-notes-placeholder");
        _notes.OnTextChanged += _ => UpdateMentorActions();
        _grantName.PlaceHolder = Loc.GetString("wg-mentor-tab-player");
        _grantName.OnTextChanged += _ => UpdateMentorActions();
        _grantName.OnTextEntered += _ => Grant();

        _changeTier.OnPressed += _ => ActOnMentor(MentorStaffAction.Tier, "");
        _restore.OnPressed += _ => ActOnMentor(MentorStaffAction.Restore, "");
        _revoke.OnConfirmed += _ =>
        {
            if (_reason.Text.Trim().Length > 0)
                ActOnMentor(MentorStaffAction.Revoke, _reason.Text);
        };
        _saveNotes.OnPressed += _ => ActOnMentor(MentorStaffAction.Notes, _notes.Text);
        _grant.OnPressed += _ => Grant();

        var side = MentorUi.Column();
        side.Margin = new Thickness(4, 0, 4, 4);
        side.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-roster-section-mentor"), first: true));
        side.AddChild(_mentorName);
        side.AddChild(_mentorState);
        side.AddChild(_noModerator);
        side.AddChild(_actionsBox);
        _tier.Margin = new Thickness(0, 4, 0, 0);
        _actionsBox.AddChild(_tier);
        _actionsBox.AddChild(_reason);
        _actionsBox.AddChild(_notes);
        var actions = MentorUi.Grid();
        actions.AddChild(_changeTier);
        actions.AddChild(_restore);
        actions.AddChild(_revoke);
        actions.AddChild(_saveNotes);
        _actionsBox.AddChild(actions);

        _actionsBox.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-roster-section-grant")));
        _actionsBox.AddChild(_grantName);
        var grant = MentorUi.Grid();
        grant.AddChild(_grantTier);
        grant.AddChild(_grant);
        _actionsBox.AddChild(grant);

        var right = MentorUi.Scroll(side);
        right.MinWidth = 290;
        right.SizeFlagsStretchRatio = 1;

        var content = MentorUi.Split(middle, right);
        content.SizeFlagsStretchRatio = 3;
        return MentorUi.Dark(MentorUi.Split(left, content));
    }

    private void OnRoster(WGMentorStaffRosterEvent ev)
    {
        _roster = ev.Rows;
        PopulateRoster();
        ShowMentor(resetInputs: false);

        // A change from this tab adds to the history; read it again.
        if (_selectedMentor is { } user && Mentor(user) != null)
            _system?.RequestHistory(user);
    }

    private void PopulateRoster()
    {
        var search = _rosterSearch.Text.Trim();
        var shown = _roster.Where(r => Matches(r, search)).ToList();

        var data = new List<ListData>();
        AddMentorGroup(data, "wg-mentor-roster-active", shown.Where(r => r.State == "active"));
        AddMentorGroup(data, "wg-mentor-roster-inactive", shown.Where(r => r.State == "inactive"));
        AddMentorGroup(data, "wg-mentor-roster-suspended", shown.Where(r => r.State == "suspended"));
        AddMentorGroup(data, "wg-mentor-roster-former", shown.Where(r => IsFormer(r)));

        _rosterList.PopulateList(data);
        _rosterEmpty.Visible = data.Count == 0;
        _rosterEmpty.Text = Loc.GetString(_roster.Count == 0 ? "wg-mentor-cmd-list-empty" : "wg-mentor-roster-filtered");
    }

    private bool Matches(MentorRosterRow row, string search)
    {
        var stateShown = row.State switch
        {
            "active" => _showActive.Pressed,
            "inactive" => _showInactive.Pressed,
            "suspended" => _showSuspended.Pressed,
            _ => _showFormer.Pressed,
        };

        if (!stateShown)
            return false;
        if (_onlineOnly.Pressed && !row.Connected)
            return false;
        if (_onDutyOnly.Pressed && !(row.Connected && row.OnDuty))
            return false;

        return search.Length == 0 || row.Name.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Adds a group, Senior Mentors first and then by name.</summary>
    private static void AddMentorGroup(List<ListData> data, string title, IEnumerable<MentorRosterRow> rows)
    {
        var sorted = rows
            .OrderByDescending(r => r.Tier)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Select(r => new MentorRosterRowData(r.User))
            .ToList();

        if (sorted.Count == 0)
            return;

        data.Add(new MentorListGroupData(Loc.GetString(title), sorted.Count));
        data.AddRange(sorted);
    }

    private void GenerateMentorRow(ListData data, ListContainerButton button)
    {
        var label = MentorUi.ListRow(data, button);
        if (data is not MentorRosterRowData row || Mentor(row.User) is not { } mentor)
            return;

        var notes = mentor.Notes.Length > 0 ? " ✎" : string.Empty;
        label.Text = Loc.GetString("wg-mentor-roster-row",
            ("player", mentor.Name), ("tier", MentoringWindow.TierName(mentor.Tier)), ("duty", Duty(mentor))) + notes;
        label.FontColorOverride = mentor.State switch
        {
            "active" when mentor.Connected && mentor.OnDuty => MentorUi.Good,
            "active" => null,
            "suspended" => MentorUi.Warm,
            _ => Color.Gray,
        };

        var tooltip = Summary(mentor);
        if (mentor.Notes.Length > 0)
            tooltip += "\n" + Loc.GetString("wg-mentor-roster-has-notes");
        button.ToolTip = tooltip;
    }

    private void SelectMentor(NetUserId user)
    {
        var changed = _selectedMentor != user;
        _selectedMentor = user;
        if (changed)
            _history = null;

        ShowMentor(resetInputs: changed);
        _system?.RequestHistory(user);
    }

    private void OnHistory(WGMentorStaffHistoryEvent ev)
    {
        if (ev.User != _selectedMentor)
            return;

        _history = ev.Lines;
        ShowMentor(resetInputs: false);
    }

    /// <summary>A history entry in words: when, what (from its stored code), who, and why.</summary>
    private static string HistoryText(MentorHistoryLine line)
    {
        var what = IoCManager.Resolve<ILocalizationManager>().TryGetString($"wg-mentor-history-{line.What.Replace(' ', '-')}", out var known) ? known : line.What;
        var by = line.By.Length > 0 ? line.By : Loc.GetString("wg-mentor-history-server");
        return Loc.GetString(line.Why is { Length: > 0 } ? "wg-mentor-history-line-why" : "wg-mentor-history-line",
            ("time", MentoringWindow.Local(line.At)), ("what", what), ("by", by), ("why", line.Why ?? ""));
    }

    private MentorRosterRow? Mentor(NetUserId user)
    {
        return _roster.FirstOrDefault(r => r.User == user);
    }

    private MentorRosterRow? SelectedMentor()
    {
        return _selectedMentor is { } user ? Mentor(user) : null;
    }

    /// <summary>Shows the selected mentor's record and fits the actions to them.</summary>
    /// <param name="resetInputs">A new pick refills the tier and notes and clears the reason.</param>
    private void ShowMentor(bool resetInputs = true)
    {
        var mentor = SelectedMentor();
        _recordPlaceholder.Visible = mentor == null;
        _recordPanel.Visible = mentor != null;
        _record.RemoveAllChildren();

        if (mentor == null)
        {
            MentorUi.SetLine(_mentorName, Loc.GetString("wg-mentor-roster-pick-first"));
            MentorUi.SetLine(_mentorState, "");
            UpdateMentorActions();
            return;
        }

        var state = StateLine(mentor);
        MentorUi.SetLine(_mentorName, mentor.Name);
        MentorUi.SetLine(_mentorState, state);
        if (resetInputs || !_notes.HasKeyboardFocus())
            _notes.Text = mentor.Notes;
        if (resetInputs)
        {
            _tier.SelectId((int) mentor.Tier);
            _reason.Clear();
            if (IsFormer(mentor))
                _grantName.Text = mentor.Name;
        }

        _record.AddChild(MentorUi.Heading(mentor.Name, first: true, clip: true));
        var sub = MentorUi.Line(sub: true);
        MentorUi.SetLine(sub, state);
        _record.AddChild(sub);

        var facts = new GridContainer { Columns = 2, HSeparationOverride = 12, Margin = new Thickness(0, 4, 0, 0) };
        Fact(facts, "wg-mentor-roster-granted", MentoringWindow.Local(mentor.GrantedAt));
        Fact(facts, "wg-mentor-roster-last-seen", MentoringWindow.Local(mentor.LastActiveAt));
        Fact(facts, "wg-mentor-board-col-resolved", mentor.Resolved.ToString());
        Fact(facts, "wg-mentor-board-col-rating",
            Loc.GetString("wg-mentor-roster-helpful-value", ("helpful", mentor.Helpful), ("rated", mentor.Rated)));
        _record.AddChild(facts);

        _record.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-tab-history")));
        if (_history == null)
            _record.AddChild(MentorUi.Note(Loc.GetString("wg-mentor-roster-history-loading")));
        else if (_history.Count == 0)
            _record.AddChild(MentorUi.Note(Loc.GetString("wg-mentor-roster-no-history")));

        foreach (var line in _history ?? new List<MentorHistoryLine>())
        {
            _record.AddChild(MentorUi.Text(HistoryText(line)));
        }

        _record.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-tab-notes")));
        _record.AddChild(mentor.Notes.Length > 0
            ? MentorUi.Text(mentor.Notes)
            : MentorUi.Note(Loc.GetString("wg-mentor-roster-no-notes")));

        UpdateMentorActions();
    }

    private static void Fact(GridContainer grid, string name, string value)
    {
        grid.AddChild(new Label { Text = Loc.GetString(name), StyleClasses = { "LabelSubText" } });
        grid.AddChild(new Label { Text = value });
    }

    /// <summary>Enables what applies to the selected mentor; what doesn't says why on hover.</summary>
    private void UpdateMentorActions()
    {
        // Roster changes need Moderator; the server refuses them anyway, so don't offer them.
        var moderator = _adminManager.HasFlag(AdminFlags.Moderator);
        _actionsBox.Visible = moderator;
        _noModerator.Visible = !moderator;

        var mentor = SelectedMentor();
        var pick = Loc.GetString("wg-mentor-roster-pick-first");
        _tier.Disabled = mentor == null;

        var sameTier = mentor != null && (int) mentor.Tier == _tier.SelectedId;
        _changeTier.Disabled = mentor == null || sameTier;
        _changeTier.ToolTip = mentor == null ? pick
            : Loc.GetString(sameTier ? "wg-mentor-tab-tier-same" : "wg-mentor-tab-tier-tooltip");

        var restorable = mentor?.State is "inactive" or "suspended";
        _restore.Disabled = !restorable;
        _restore.ToolTip = mentor == null ? pick
            : Loc.GetString(restorable ? "wg-mentor-tab-restore-tooltip" : "wg-mentor-tab-restore-unavailable");

        var former = mentor != null && IsFormer(mentor);
        var reason = _reason.Text.Trim().Length > 0;
        _revoke.Disabled = mentor == null || former || !reason;
        _revoke.ToolTip = mentor == null ? pick
            : Loc.GetString(former ? "wg-mentor-tab-revoke-former"
                : reason ? "wg-mentor-tab-revoke-tooltip" : "wg-mentor-tab-revoke-no-reason");

        var notesChanged = mentor != null && _notes.Text != mentor.Notes;
        _saveNotes.Disabled = !notesChanged;
        _saveNotes.ToolTip = mentor == null ? pick
            : Loc.GetString(notesChanged ? "wg-mentor-tab-notes-tooltip" : "wg-mentor-tab-notes-unchanged");

        var named = _grantName.Text.Trim().Length > 0;
        _grant.Disabled = !named;
        _grant.ToolTip = Loc.GetString(named ? "wg-mentor-tab-grant-tooltip" : "wg-mentor-tab-grant-no-name");
    }

    private void ActOnMentor(MentorStaffAction action, string text)
    {
        if (SelectedMentor() is not { } mentor)
            return;

        _system?.StaffAction(action, mentor.User.UserId.ToString(), (MentorTier) _tier.SelectedId, text);
    }

    private void Grant()
    {
        var name = _grantName.Text.Trim();
        if (name.Length == 0)
            return;

        _system?.StaffAction(MentorStaffAction.Grant, name, (MentorTier) _grantTier.SelectedId, "");
    }

    private static bool IsFormer(MentorRosterRow row)
    {
        return row.State is not ("active" or "inactive" or "suspended");
    }

    private static string Duty(MentorRosterRow row)
    {
        return row.Connected
            ? Loc.GetString(row.OnDuty ? "wg-mentor-tab-on-duty" : "wg-mentor-tab-online")
            : Loc.GetString("wg-mentor-tab-offline");
    }

    private static string StateLine(MentorRosterRow row)
    {
        return Loc.GetString("wg-mentor-roster-state",
            ("tier", MentoringWindow.TierName(row.Tier)),
            ("state", Loc.GetString($"wg-mentor-state-{row.State}")),
            ("duty", Duty(row)));
    }

    /// <summary>Everything about a mentor that a row cuts off, for its tooltip.</summary>
    private static string Summary(MentorRosterRow row)
    {
        return Loc.GetString("wg-mentor-tab-row",
            ("player", row.Name), ("tier", MentoringWindow.TierName(row.Tier)),
            ("state", Loc.GetString($"wg-mentor-state-{row.State}")), ("duty", Duty(row)),
            ("resolved", row.Resolved), ("helpful", row.Helpful), ("rated", row.Rated),
            ("active", MentoringWindow.Local(row.LastActiveAt)));
    }

    #endregion

    #region Tickets

    private Control BuildTickets()
    {
        // Left: the search and its results.
        _ticketSearch.PlaceHolder = Loc.GetString("wg-mentor-tab-search");
        _ticketSearch.OnTextEntered += _ => Request();
        var go = new Button { Text = Loc.GetString("wg-mentor-tab-search-button"), StyleClasses = { "OpenLeft" } };
        go.OnPressed += _ => Request();
        var searchRow = MentorUi.Row();
        searchRow.AddChild(_ticketSearch);
        searchRow.AddChild(go);

        _ticketList.GenerateItem = GenerateTicketRow;
        _ticketList.ItemPressed = (_, data) =>
        {
            if (data is not MentorTicketRowData row)
                return;

            _selectedTicket = row.Id;
            ShowTicket();
            _system?.RequestTranscript(row.Id);
        };

        var left = MentorUi.Column(4);
        left.MinWidth = 250;
        left.SizeFlagsStretchRatio = 1;
        left.VerticalExpand = true;
        left.AddChild(searchRow);
        left.AddChild(_ticketList);
        left.AddChild(_ticketEmpty);

        // Middle: the transcript.
        var middle = MentorUi.Column();
        middle.MinWidth = 320;
        middle.SizeFlagsStretchRatio = 2;
        middle.VerticalExpand = true;
        middle.Margin = new Thickness(4, 0);
        middle.AddChild(_transcriptPlaceholder);
        middle.AddChild(_transcriptPanel);

        // Right: the ticket, and searches from it.
        _playerTickets.OnPressed += _ => SearchFrom(t => t.Player);
        _mentorTickets.OnPressed += _ => SearchFrom(t => t.Mentor);

        var side = MentorUi.Column();
        side.Margin = new Thickness(4, 0, 4, 4);
        side.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-tab-ticket-section"), first: true));
        side.AddChild(_ticketTitle);
        side.AddChild(_ticketAsker);
        side.AddChild(_ticketMentor);
        side.AddChild(_ticketClosed);
        side.AddChild(_ticketRating);
        var actions = MentorUi.Grid();
        actions.AddChild(_playerTickets);
        actions.AddChild(_mentorTickets);
        side.AddChild(actions);

        var right = MentorUi.Scroll(side);
        right.MinWidth = 260;
        right.SizeFlagsStretchRatio = 1;

        var content = MentorUi.Split(middle, right);
        content.SizeFlagsStretchRatio = 3;
        return MentorUi.Dark(MentorUi.Split(left, content));
    }

    private void OnTickets(WGMentorStaffTicketsEvent ev)
    {
        _tickets = ev.Rows;
        if (_selectedTicket is { } id && _tickets.All(t => t.Id != id))
        {
            _selectedTicket = null;
            _transcript.RemoveAllChildren();
        }

        // Grouped by the day they were opened, newest first.
        var data = new List<ListData>();
        foreach (var day in _tickets.OrderByDescending(t => t.OpenedAt)
                     .GroupBy(t => DateTime.SpecifyKind(t.OpenedAt, DateTimeKind.Utc).ToLocalTime().Date))
        {
            var rows = day.Select(t => new MentorTicketRowData(t.Id)).ToList();
            data.Add(new MentorListGroupData(day.Key.ToString("yyyy-MM-dd"), rows.Count));
            data.AddRange(rows);
        }

        _ticketList.PopulateList(data);
        _ticketEmpty.Visible = data.Count == 0;
        ShowTicket();
    }

    private void GenerateTicketRow(ListData data, ListContainerButton button)
    {
        var label = MentorUi.ListRow(data, button);
        if (data is not MentorTicketRowData row || _tickets.FirstOrDefault(t => t.Id == row.Id) is not { } ticket)
            return;

        label.Text = Loc.GetString("wg-mentor-tab-ticket-line",
            ("id", ticket.Id), ("time", MentoringWindow.Local(ticket.OpenedAt)[11..]),
            ("character", ticket.Character), ("player", ticket.Player),
            ("rating", ticket.Rating switch
            {
                > 0 => "up",
                < 0 => "down",
                _ => "none",
            }));
        if (ticket.Mentor.Length == 0)
            label.FontColorOverride = MentorUi.Warm;

        button.ToolTip = TicketSummary(ticket);
    }

    private MentorTicketRow? SelectedTicket()
    {
        return _selectedTicket is { } id ? _tickets.FirstOrDefault(t => t.Id == id) : null;
    }

    private void ShowTicket()
    {
        var ticket = SelectedTicket();
        _transcriptPlaceholder.Visible = _selectedTicket == null;
        _transcriptPanel.Visible = _selectedTicket != null;

        MentorUi.SetLine(_ticketTitle, ticket != null
            ? Loc.GetString("wg-mentor-tab-ticket-title", ("id", ticket.Id), ("date", MentoringWindow.Local(ticket.OpenedAt)))
            : Loc.GetString("wg-mentor-tab-transcript-none"));
        MentorUi.SetLine(_ticketAsker, ticket != null
            ? Loc.GetString("wg-mentor-tab-ticket-asker", ("character", ticket.Character), ("player", ticket.Player))
            : "");
        MentorUi.SetLine(_ticketMentor, ticket == null ? ""
            : ticket.Mentor.Length > 0
                ? Loc.GetString("wg-mentor-tab-ticket-mentor", ("mentor", ticket.Mentor))
                : Loc.GetString("wg-mentor-tab-ticket-unanswered"));
        MentorUi.SetLine(_ticketClosed, ticket is { CloseReason.Length: > 0 }
            ? Loc.GetString("wg-mentor-tab-ticket-closed", ("reason", CloseReasonText(ticket.CloseReason)))
            : "");
        _ticketClosed.Visible = ticket is { CloseReason.Length: > 0 };
        MentorUi.SetLine(_ticketRating, ticket == null ? ""
            : Loc.GetString(ticket.Rating switch
            {
                > 0 => "wg-mentor-tab-ticket-helpful",
                < 0 => "wg-mentor-tab-ticket-unhelpful",
                _ => "wg-mentor-tab-ticket-unrated",
            }));

        _playerTickets.Disabled = ticket == null;
        _playerTickets.ToolTip = Loc.GetString(ticket == null ? "wg-mentor-tab-ticket-pick-first" : "wg-mentor-tab-ticket-player-tooltip");
        var answered = ticket is { Mentor.Length: > 0 };
        _mentorTickets.Disabled = !answered;
        _mentorTickets.ToolTip = Loc.GetString(ticket == null ? "wg-mentor-tab-ticket-pick-first"
            : answered ? "wg-mentor-tab-ticket-mentor-tooltip" : "wg-mentor-tab-ticket-unanswered");
    }

    private void SearchFrom(Func<MentorTicketRow, string> name)
    {
        if (SelectedTicket() is not { } ticket || name(ticket).Length == 0)
            return;

        _ticketSearch.Text = name(ticket);
        Request();
    }

    private void OnTranscript(WGMentorTranscriptEvent ev)
    {
        _selectedTicket = ev.Id;
        ShowTicket();
        _transcript.RemoveAllChildren();

        var ticket = _tickets.FirstOrDefault(t => t.Id == ev.Id);
        var asker = ticket != null ? $"{ticket.Character} ({ticket.Player})" : null;
        foreach (var line in ev.Lines)
        {
            _transcript.AddChild(Bubble(line, asker));
        }

        if (ev.Lines.Count == 0)
            _transcript.AddChild(MentorUi.Note(Loc.GetString("wg-mentor-tab-transcript-empty")));
    }

    /// <summary>
    /// One stored line as a chat bubble. The server sends "HH:mm sender: text", or "HH:mm text" for a notice; the
    /// asker is "Character (player)" on the left, a mentor (a username, no spaces) on the right.
    /// </summary>
    private static Control Bubble(string line, string? asker)
    {
        var time = string.Empty;
        var text = line;
        if (line.Length > 6 && line[2] == ':' && line[5] == ' ')
        {
            time = line.Substring(0, 5);
            text = line.Substring(6);
        }

        string? sender = null;
        var side = WGChatBubbleSide.Center;
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (asker != null && text.StartsWith(asker + ": ", StringComparison.Ordinal))
        {
            sender = asker;
            side = WGChatBubbleSide.Left;
        }
        else if (colon > 0)
        {
            var name = text.Substring(0, colon);
            if (!name.Contains(' '))
            {
                sender = name;
                side = WGChatBubbleSide.Right;
            }
            else if (name.EndsWith(')') && name.Contains(" ("))
            {
                sender = name;
                side = WGChatBubbleSide.Left;
            }
        }

        if (sender != null)
            text = text.Substring(sender.Length + 2);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        if (sender != null)
            body.AddChild(new Label { Text = sender, StyleClasses = { "LabelSubText" }, ClipText = true });
        body.AddChild(MentorGuideLinks.Label(text, IoCManager.Resolve<IPrototypeManager>()));
        if (time.Length > 0)
        {
            body.AddChild(new Label
            {
                Text = time,
                StyleClasses = { "LabelSubText" },
                HorizontalAlignment = side == WGChatBubbleSide.Left ? HAlignment.Left : HAlignment.Right,
            });
        }

        var notice = side == WGChatBubbleSide.Center;
        var color = side switch
        {
            WGChatBubbleSide.Left => Color.FromHex("#30303a"),
            WGChatBubbleSide.Right => Color.FromHex("#22344d"),
            _ => Color.FromHex("#00000000"),
        };

        var bubble = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = color,
                BorderColor = notice ? Color.FromHex("#55555f") : color,
                BorderThickness = notice ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 2,
            },
            Children = { body },
        };

        return new WGChatBubbleRow(side, bubble);
    }

    private static string TicketSummary(MentorTicketRow ticket)
    {
        return Loc.GetString("wg-mentor-tab-ticket-row",
            ("id", ticket.Id), ("date", MentoringWindow.Local(ticket.OpenedAt)),
            ("player", ticket.Player), ("character", ticket.Character),
            ("mentor", ticket.Mentor.Length > 0 ? ticket.Mentor : Loc.GetString("wg-mentor-tab-ticket-nobody")),
            ("reason", ticket.CloseReason.Length > 0 ? CloseReasonText(ticket.CloseReason) : Loc.GetString("wg-mentor-tab-ticket-open")));
    }

    /// <summary>How a ticket closed, from its stored code; a code it doesn't know as it is.</summary>
    private static string CloseReasonText(string reason)
    {
        return IoCManager.Resolve<ILocalizationManager>().TryGetString($"wg-mentor-close-{reason.Replace('_', '-')}", out var text) ? text : reason;
    }

    #endregion

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (!_systems.TryGetEntitySystem(out _system))
            return;

        _system.RosterReceived += OnRoster;
        _system.TicketsReceived += OnTickets;
        _system.TranscriptReceived += OnTranscript;
        _system.HistoryReceived += OnHistory;
        _system.StaffResult += OnResult;
        _adminManager.AdminStatusUpdated += OnAdminStatus;
        OnAdminStatus();

        // Reopened on this tab: VisibilityChanged doesn't fire, as the tab itself stayed visible.
        if (VisibleInTree)
            Request();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _adminManager.AdminStatusUpdated -= OnAdminStatus;
        if (_system != null)
        {
            _system.RosterReceived -= OnRoster;
            _system.TicketsReceived -= OnTickets;
            _system.TranscriptReceived -= OnTranscript;
            _system.HistoryReceived -= OnHistory;
            _system.StaffResult -= OnResult;
        }

        _system = null;
    }

    private void OnAdminStatus()
    {
        UpdateMentorActions();
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible)
        {
            ShrinkWindow();
            return;
        }

        GrowWindow();
        Request();
    }

    /// <summary>Asks the server for the part of the tab that is showing.</summary>
    private void Request()
    {
        switch (_tabs.CurrentTab)
        {
            case RosterTab:
                _system?.RequestStaff(MentorStaffView.Roster);
                break;
            case ApplicationsTab:
                _applications.Request();
                break;
            case TicketsTab:
                _system?.RequestStaff(MentorStaffView.Tickets, _ticketSearch.Text);
                break;
            default:
                _board.Request();
                break;
        }
    }

    private void OnResult(MentorStaffResultKind kind, string message)
    {
        // Review results show in the applications list.
        if (kind == MentorStaffResultKind.Roster)
            MentorUi.SetLine(_result, message);
    }

    private BaseWindow? AdminWindow()
    {
        var parent = Parent;
        while (parent != null && parent is not BaseWindow)
        {
            parent = parent.Parent;
        }

        return parent as BaseWindow;
    }

    /// <summary>Makes the admin menu big enough for this tab, which it doesn't measure until shown.</summary>
    private void GrowWindow()
    {
        if (AdminWindow() is not { } window)
            return;

        window.Measure(Vector2Helpers.Infinity);
        var wanted = Vector2.Max(window.Size, window.DesiredSize);
        if (wanted == window.Size)
            return;

        _sizeBefore ??= window.Size;
        window.SetSize = wanted;
    }

    /// <summary>Gives the admin menu back the size it had before this tab grew it, for the other tabs.</summary>
    private void ShrinkWindow()
    {
        if (_sizeBefore is not { } size || AdminWindow() is not { } window)
            return;

        _sizeBefore = null;
        window.SetSize = size;
    }
}

/// <summary>A mentor's row in the roster list.</summary>
public sealed record MentorRosterRowData(NetUserId User) : ListData;

/// <summary>A stored ticket's row in the search results.</summary>
public sealed record MentorTicketRowData(int Id) : ListData;
