using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client._WG.AHelpTickets;
using Content.Client._WG.ChatInput;
using Content.Client._WG.Mentors;
using Content.Client._WG.ShipAccess;
using Content.Client._WG.ShipAdmin;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.MentorObserve;
using Content.Shared._WG.Mentors;
using Content.Shared.Guidebook;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>Everything the Mentor Help window shows, rebuilt from the client systems on each change.</summary>
public sealed class MentorHelpWindowState
{
    public MentorHelpPlayerTicket? Own;

    /// <summary>The asker's other questions this round, all closed, newest first.</summary>
    public IReadOnlyList<MentorHelpPlayerTicket> History = Array.Empty<MentorHelpPlayerTicket>();

    public bool Responder;
    public bool Staff;
    public bool IsMentor;
    public bool OnDuty;
    public bool StartOffDuty;
    public bool ShowCrown;
    public int MentorsOnDuty;
    public IEnumerable<MentorHelpTicketView> Tickets = Array.Empty<MentorHelpTicketView>();
    public IReadOnlyList<MentorCannedAnswer> Canned = Array.Empty<MentorCannedAnswer>();
    public bool CanEditCanned;
    public bool Sound;
    public bool ShowStaff;
    public MentorTier Tier;

    /// <summary>Watching and critters: the prompt waiting for this player, and where their visits stand.</summary>
    public WGMentorVisitPromptEvent? VisitPrompt;
    public WGMentorVisitStateEvent Visits = new();

    /// <summary>The critters this mentor may join as, by prototype id and name; empty when they may not.</summary>
    public List<(string Id, string Name)> Critters = new();

    /// <summary>The key bound to Return to body, or null when none is.</summary>
    public string? ReturnKey;

    /// <summary>How far the server's clock is ahead of this PC's; times from the server are compared with ours plus this.</summary>
    public TimeSpan ClockOffset;

    /// <summary>Staff who may read mentor applications: the Adminhelp or Moderator flag.</summary>
    public bool ApplicationStaff;
}

/// <summary>
/// The Mentor Help window, laid out like the staff ticket panel. The asker's tab has the question as chat bubbles with
/// its actions in a column on the right. The responder's queue has the questions on the left, grouped and searchable,
/// the conversation in the middle, and the actions on the selected question in a column on the right.
/// </summary>
public sealed partial class MentorHelpWindow : DefaultWindow
{
    public event Action<string, string?, bool>? OpenPressed;
    public event Action<int?, string>? PostPressed;
    public event Action<int, MentorHelpAction, string?, string?>? ActionPressed;
    public event Action<MentorHelpPlayerAction, bool, string?>? PlayerActionPressed;
    public event Action? AskStaffPressed;
    public event Action<bool>? DutyToggled;
    public event Action<bool>? StartOffDutyToggled;
    public event Action<bool>? CrownToggled;
    public event Action<bool>? SoundToggled;
    public event Action<bool>? ShowStaffToggled;
    public event Action<int?, bool>? TypingChanged;
    public event Action<MentorCannedAnswer>? CannedSaved;
    public event Action<int>? CannedDeleted;

    private const int AskTab = 0;
    private const int QueueTab = 1;
    private const int HistoryTab = 2;
    private const int BoardTab = 3;
    private const int ApplicationsTab = 4;
    private const int SettingsTab = 5;

    /// <summary>How long a confirm button waits for its second press.</summary>
    private static readonly TimeSpan ConfirmTime = TimeSpan.FromSeconds(4);

    private static readonly Color WaitingColor = Color.FromHex("#ffe08a");

    private readonly IPrototypeManager _prototypes;
    private readonly IUserInterfaceManager _ui;

    private readonly Label _onDuty = new() { StyleClasses = { "LabelSubText" }, HorizontalExpand = true, ClipText = true };
    private readonly Label _staffMode = new() { StyleClasses = { "LabelSubText" } };
    private readonly TabContainer _tabs = new() { VerticalExpand = true };
    private readonly Label _notice = new() { FontColorOverride = Color.Khaki, ClipText = true, HorizontalExpand = true, MouseFilter = MouseFilterMode.Stop };
    private readonly MentorBoardControl _board = new() { VerticalExpand = true };
    private readonly MentorApplicationsControl _applications = new() { VerticalExpand = true };
    private readonly MentorHistoryControl _history = new();

    // The asker's tab: the form, then their question as a chat with its actions on the right.
    private readonly BoxContainer _form = Column();
    private readonly Button _newQuestion = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
    private readonly Button _askBack = new();
    private bool _askAnother;
    private readonly WGShipAdminDropdown _topic = new() { HorizontalExpand = true };
    private readonly CheckBox _secret = new();
    private readonly WGComposer _question = Composer(72);
    private readonly BoxContainer _suggestions = Column();
    private readonly BoxContainer _noneOnDuty = Column();
    private readonly BoxContainer _ownBox = Column();
    private readonly MentorChatView _ownChat = new(readerIsAsker: true);
    private readonly BoxContainer _ownReplyRow = Row();
    private readonly WGComposer _ownReply = Composer(56);
    private readonly BoxContainer _ownColumn = SideBox();
    private readonly ScrollContainer _ownSide;
    private readonly Label _ownTitle = Line();
    private readonly RichTextLabel _ownStatus = new();
    private readonly GridContainer _ownActions = Grid(1);
    private readonly WGWarnButton _end = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
    private readonly Button _ownStaff = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
    private readonly Button _ownReopen = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
    private readonly WGWarnButton _report = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { "OpenBoth" } };
    private readonly Label _reopenHint = Line(sub: true);
    private readonly BoxContainer _rateBox = Column();
    private readonly LineEdit _rateComment = new() { HorizontalExpand = true };

    // The settings page.
    private readonly CheckBox _duty = new();
    private readonly CheckBox _startOff = new();
    private readonly CheckBox _crown = new();
    private readonly CheckBox _sound = new();
    private readonly CheckBox _showStaff = new();

    // The responder's queue: the list on the left.
    private readonly RichTextLabel _offDuty = new() { Visible = false };
    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly Button _filterMine = Filter("wg-mhelp-filter-mine", "wg-mhelp-filter-mine-tooltip", "OpenRight");
    private readonly Button _filterWaiting = Filter("wg-mhelp-filter-waiting", "wg-mhelp-filter-waiting-tooltip", "OpenBoth");
    private readonly Button _filterClosed = Filter("wg-mhelp-filter-closed", "wg-mhelp-filter-closed-tooltip", "OpenLeft");
    private readonly BoxContainer _queue = Column();
    private string? _queueKey;

    // The middle: the conversation, the reply box and the tools under it.
    private readonly RichTextLabel _pickHint = new() { VerticalExpand = true, Margin = new Thickness(8) };
    private readonly MentorChatView _chat = new(readerIsAsker: false);
    private readonly RichTextLabel _mineNote = new();
    private readonly BoxContainer _ticketReplyRow = Row();
    private readonly LineEdit _ticketReply = new() { HorizontalExpand = true };
    private readonly BoxContainer _tools = Column();
    private readonly WGShipAdminDropdown _cannedPick = new() { HorizontalExpand = true, MinWidth = 80, StyleClasses = { "OpenRight" } };
    private readonly Button _cannedInsert = new() { StyleClasses = { "OpenBoth" } };
    private readonly Label _cannedNone = new() { HorizontalExpand = true, ClipText = true, StyleClasses = { "LabelSubText" } };
    private readonly Button _cannedEdit = new() { ToggleMode = true, StyleClasses = { "OpenLeft" } };
    private readonly BoxContainer _cannedEditor = Column();
    private readonly LineEdit _cannedTitle = new() { HorizontalExpand = true };
    private readonly LineEdit _cannedText = new() { HorizontalExpand = true };
    private readonly LineEdit _cannedGuide = new() { HorizontalExpand = true };
    private WGGuidePickerWindow? _guidePicker;
    private WGSettingPickerWindow? _settingPicker;
    // The answer picked in the list, and the one the editor saves to (0 for a new answer); both by id.
    private int _cannedSelected;
    private int _cannedEditing;
    private string? _cannedKey;
    private bool _ownTyping;
    private int? _typingTicket;

    /// <summary>When a typing mark was last sent; the server drops one after 10 s, so it is renewed while typing.</summary>
    private DateTime _typingSentAt;

    private static readonly TimeSpan TypingRenew = TimeSpan.FromSeconds(5);
    private readonly Dictionary<int, string> _drafts = new();

    // Text sent and not yet confirmed: it stays in its box until the server's update shows it arrived, and stays put
    // if a notice says it was refused.
    private string? _sentQuestion;
    private int? _sentQuestionAfter;
    private string? _sentOwnReply;
    private int _sentOwnReplyLines;
    private (int Ticket, string Text, int Lines)? _sentTicketReply;
    private string? _sentRating;
    private DateTime _sentAt;

    /// <summary>How soon the same text may be sent again while the first is still unconfirmed.</summary>
    private static readonly TimeSpan ResendTime = TimeSpan.FromSeconds(3);

    /// <summary>The waiting times in the list are redrawn this often, without an update from the server.</summary>
    private static readonly TimeSpan ClockRedraw = TimeSpan.FromSeconds(20);

    private DateTime _nextClockRedraw;

    // The right: the selected question and what can be done with it.
    private readonly BoxContainer _sideColumn = SideBox();
    private readonly ScrollContainer _side;
    private readonly WGWrappedLabel _headerTitle = new() { HorizontalExpand = true, MouseFilter = MouseFilterMode.Stop };
    private readonly Label _headerName = Line();
    private readonly Label _headerTags = Line(sub: true);
    private readonly GridContainer _actionGrid = Grid(1);
    private readonly Button _claim = GridButton("wg-mhelp-claim", "wg-mhelp-claim-tooltip");
    private readonly Button _unclaim = GridButton("wg-mhelp-unclaim", "wg-mhelp-unclaim-tooltip");
    private readonly WGWarnButton _resolve = GridConfirm("wg-mhelp-resolve", "wg-mhelp-resolve-warning", "wg-mhelp-resolve-tooltip");
    private readonly WGWarnButton _escalate = GridConfirm("wg-mhelp-escalate", "wg-mhelp-escalate-warning", "wg-mhelp-escalate-tooltip");
    private readonly Button _reopen = GridButton("wg-mhelp-reopen", "wg-mhelp-reopen-tooltip");
    private readonly BoxContainer _handSection = Column();
    private readonly WGShipAdminDropdown _handTo = new() { HorizontalExpand = true, StyleClasses = { "OpenRight" } };
    private readonly Button _handToButton = new() { StyleClasses = { "OpenLeft" } };
    private readonly RichTextLabel _handToNone = new();
    private readonly BoxContainer _takeSection = Column();
    private readonly LineEdit _note = new() { HorizontalExpand = true };

    /// <summary>The question the action column was last set up for, so a confirm press is forgotten on a switch.</summary>
    private int? _actionsTicket;

    private int? _selected;
    private MentorHelpWindowState _state = new();

    public MentorHelpWindow()
    {
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _ui = IoCManager.Resolve<IUserInterfaceManager>();
        _ownSide = SideColumn(_ownColumn);
        _side = SideColumn(_sideColumn);

        // A long canned title, username, animal or topic name mustn't widen its column past what the split gives it.
        ClipPicked(_topic);
        ClipPicked(_cannedPick);
        ClipPicked(_handTo);
        ClipPicked(_critterPick);
        Title = Loc.GetString("wg-mhelp-window-title");
        MinSize = new Vector2(920, 540);
        SetSize = new Vector2(980, 680);

        var header = Row();
        header.AddChild(_onDuty);
        _staffMode.Text = Loc.GetString("wg-mhelp-mode-staff");
        header.AddChild(_staffMode);

        var root = Column();
        root.Margin = new Thickness(6);
        root.VerticalExpand = true;
        root.HorizontalExpand = true;
        root.AddChild(header);
        root.AddChild(_tabs);
        root.AddChild(_notice);
        Contents.AddChild(root);

        _tabs.AddChild(BuildAsk());
        _tabs.AddChild(BuildQueue());
        _tabs.AddChild(Dark(_history));
        _tabs.AddChild(_board);
        _tabs.AddChild(_applications);
        _tabs.AddChild(BuildSettings());
        _tabs.SetTabTitle(AskTab, Loc.GetString("wg-mhelp-window-title"));
        _tabs.SetTabTitle(QueueTab, Loc.GetString("wg-mhelp-queue-title"));
        _tabs.SetTabTitle(HistoryTab, Loc.GetString("wg-mhelp-history-tab"));
        _tabs.SetTabTitle(BoardTab, Loc.GetString("wg-mentor-board-tab"));
        _tabs.SetTabTitle(ApplicationsTab, Loc.GetString("wg-mentor-tab-applications"));
        _tabs.SetTabTitle(SettingsTab, Loc.GetString("wg-mhelp-settings-tab"));
        OnClose += () =>
        {
            _guidePicker?.Close();
            _settingPicker?.Close();
        };
        _tabs.OnTabChanged += tab =>
        {
            if (tab == HistoryTab)
                _history.Request();
            else if (tab == BoardTab)
                _board.Request();
            else if (tab == ApplicationsTab)
                _applications.Request();
        };
    }

    /// <summary>
    /// Fills the question box, as when a how-to question comes over from the ahelp; the reply box instead when the
    /// player already has an open question, since the question box is hidden then.
    /// </summary>
    public void SetQuestion(string text)
    {
        if (_state.Own is { Status: not MentorTicketStatus.Closed })
        {
            _ownReply.Text = text;
        }
        else
        {
            _question.Text = text;
            _askAnother = true;
            UpdateOwn();
        }

        _tabs.CurrentTab = AskTab;
    }

    /// <summary>Whether the Ask tab, with this player's own question, is in front.</summary>
    public bool ShowsAsk => _tabs.CurrentTab == AskTab;

    /// <summary>Whether a question is selected with the queue in front.</summary>
    public bool ShowsTicket(int ticket)
    {
        return _tabs.CurrentTab == QueueTab && _selected == ticket;
    }

    /// <summary>Opens the queue on a question; false when it isn't listed any more.</summary>
    public bool ShowTicket(int ticket)
    {
        if (_state.Tickets.All(t => t.Id != ticket))
            return false;

        SelectTicket(ticket);
        _tabs.CurrentTab = QueueTab;
        RefreshQueue();
        return true;
    }

    /// <summary>
    /// Shows a notice from the server under the tabs. A notice is how a refusal arrives, so text waiting for the
    /// server's word stays in its box for the player to fix or send again.
    /// </summary>
    public void ShowNotice(string text)
    {
        _notice.Text = text;
        _notice.ToolTip = text.Length > 0 ? text : null;
        if (text.Length > 0)
        {
            _sentQuestion = null;
            _sentOwnReply = null;
            _sentTicketReply = null;
            _sentRating = null;
        }
    }

    /// <summary>Brings the asker's tab to the front, as when a Mentor asks to visit.</summary>
    public void ShowAskTab()
    {
        _tabs.CurrentTab = AskTab;
    }

    public void SetState(MentorHelpWindowState state)
    {
        // A notice about an earlier question goes once a new one is asked.
        if (state.Own != null && state.Own.Id != _state.Own?.Id)
            ShowNotice(string.Empty);

        ConfirmSent(state);
        _state = state;
        _onDuty.Text = Loc.GetString("wg-mhelp-on-duty", ("count", state.MentorsOnDuty));
        _staffMode.Visible = state.Staff;

        UpdateOwn();
        UpdateEarlier();

        var showQueue = state.Responder || state.IsMentor;
        _tabs.SetTabVisible(QueueTab, showQueue);
        _tabs.SetTabVisible(HistoryTab, state.IsMentor || state.Staff);
        _tabs.SetTabVisible(BoardTab, state.IsMentor || state.Staff);
        _tabs.SetTabVisible(ApplicationsTab, state.ApplicationStaff || state.IsMentor && state.Tier == MentorTier.Senior);
        _tabs.SetTabVisible(SettingsTab, state.IsMentor || state.Responder);
        if (!_tabs.GetTabVisible(_tabs.CurrentTab))
            _tabs.CurrentTab = AskTab;

        UpdateSettings();
        UpdateQueue();
    }

    #region Building

    private Control BuildAsk()
    {
        var main = Column();
        main.HorizontalExpand = true;
        main.VerticalExpand = true;

        foreach (var line in new[] { "wg-mhelp-intro", "wg-mhelp-intro-rules" })
        {
            // Centred by its own width, so a narrow window still wraps it.
            var intro = new RichTextLabel { HorizontalAlignment = HAlignment.Center };
            intro.SetMessage(Loc.GetString(line));
            _form.AddChild(intro);
        }

        // The form for a new question.
        var topicRow = Row();
        topicRow.AddChild(new Label { Text = Loc.GetString("wg-mhelp-topic-label"), MinWidth = 80 });
        for (var i = 0; i < MentorHelpTopics.All.Length; i++)
        {
            _topic.AddItem(Loc.GetString($"wg-mhelp-topic-{MentorHelpTopics.All[i]}"), i);
        }

        _topic.SelectId(MentorHelpTopics.All.Length - 1);
        topicRow.AddChild(_topic);
        _form.AddChild(topicRow);

        _secret.Text = Loc.GetString("wg-mhelp-secret-box");
        _secret.ToolTip = Loc.GetString("wg-mhelp-secret-hint");
        _form.AddChild(_secret);

        _question.Placeholder = Loc.GetString("wg-mhelp-question-placeholder");
        _question.SendText = Loc.GetString("wg-mhelp-send");
        _question.OnSend += _ => Ask();
        _question.OnTextChanged += UpdateSuggestions;
        _question.AddUnderEditor(LinkButtons(_question));
        _form.AddChild(_question);
        _form.AddChild(_suggestions);

        var none = new RichTextLabel();
        none.SetMessage(Loc.GetString("wg-mhelp-none-on-duty-form"));
        _noneOnDuty.AddChild(none);
        _noneOnDuty.AddChild(Button("wg-mhelp-ask-staff", () => AskStaffPressed?.Invoke()));
        _form.AddChild(_noneOnDuty);

        // While asking something else, the way back to the last question's rating and Reopen.
        _askBack.Text = Loc.GetString("wg-mhelp-ask-back");
        _askBack.HorizontalAlignment = HAlignment.Left;
        _askBack.OnPressed += _ =>
        {
            _askAnother = false;
            UpdateOwn();
        };
        _form.AddChild(_askBack);
        main.AddChild(_form);

        _newQuestion.Text = Loc.GetString("wg-mhelp-ask-another");
        _newQuestion.OnPressed += _ =>
        {
            _askAnother = true;
            UpdateOwn();
        };
        _ownActions.AddChild(_newQuestion);

        // The question itself takes the rest of the page, its reply box right under it.
        _ownBox.VerticalExpand = true;
        _ownBox.AddChild(_ownChat);
        _ownReplyRow.SeparationOverride = 0;
        _ownReply.Placeholder = Loc.GetString("wg-mhelp-reply-placeholder");
        _ownReply.SendText = Loc.GetString("wg-mhelp-reply");
        _ownReply.OnSend += _ => ReplyOwn();
        _ownReply.OnTextChanged += () => SetOwnTyping(_ownReply.Text.Length > 0);
        _ownReply.AddUnderEditor(LinkButtons(_ownReply));
        _ownReplyRow.AddChild(_ownReply);
        _ownBox.AddChild(_ownReplyRow);
        main.AddChild(_ownBox);
        main.AddChild(BuildEarlier());

        // The column on the right: where the question stands and what the asker can do.
        _ownColumn.AddChild(Heading("wg-mhelp-section-your-question", top: false));
        _ownColumn.AddChild(_ownTitle);
        _ownColumn.AddChild(_ownStatus);

        _end.Text = Loc.GetString("wg-mhelp-end");
        _end.Warning = Loc.GetString("wg-mhelp-end-warning");
        _end.ResetTime = ConfirmTime;
        _end.OnConfirmed += _ => PlayerActionPressed?.Invoke(MentorHelpPlayerAction.End, false, null);
        _ownActions.AddChild(_end);

        _ownStaff.Text = Loc.GetString("wg-mhelp-ask-staff");
        _ownStaff.OnPressed += _ => AskStaffPressed?.Invoke();
        _ownActions.AddChild(_ownStaff);

        _ownReopen.Text = Loc.GetString("wg-mhelp-reopen");
        _ownReopen.OnPressed += _ => PlayerActionPressed?.Invoke(MentorHelpPlayerAction.Reopen, false, null);
        _ownActions.AddChild(_ownReopen);

        _report.Text = Loc.GetString("wg-mhelp-report");
        _report.Warning = Loc.GetString("wg-mhelp-report-warning");
        _report.ResetTime = ConfirmTime;
        _report.OnConfirmed += _ => PlayerActionPressed?.Invoke(MentorHelpPlayerAction.Report, false, null);
        _ownActions.AddChild(_report);
        _ownColumn.AddChild(_ownActions);
        _ownColumn.AddChild(_reopenHint);

        _rateBox.AddChild(Heading("wg-mhelp-section-rate"));
        var rate = Grid(1);
        rate.AddChild(GridButton("wg-mhelp-rate-up", null, () => Rate(true)));
        rate.AddChild(GridButton("wg-mhelp-rate-down", null, () => Rate(false)));
        _rateBox.AddChild(rate);
        _rateComment.PlaceHolder = Loc.GetString("wg-mhelp-rate-comment");
        _rateComment.ToolTip = Loc.GetString("wg-mhelp-rate-comment");
        _rateBox.AddChild(_rateComment);
        _ownColumn.AddChild(_rateBox);

        _ownColumn.AddChild(BuildVisitBox());

        // The side column keeps its width and the page takes the rest, as on the queue. In a plain row the intro's
        // wrapping text asks for the whole width and pushes the side column over the form and off the window.
        var page = new MentorColumns(new Control { Visible = false }, main, _ownSide)
        {
            Margin = new Thickness(4),
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        return Dark(page);
    }

    private Control BuildSettings()
    {
        var page = Column();
        page.Margin = new Thickness(8);

        _duty.Text = Loc.GetString("wg-mentor-duty-toggle");
        _duty.OnToggled += args => DutyToggled?.Invoke(args.Pressed);
        _startOff.Text = Loc.GetString("wg-mentor-duty-start-off");
        _startOff.OnToggled += args => StartOffDutyToggled?.Invoke(args.Pressed);
        _crown.Text = Loc.GetString("wg-mentor-crown-option");
        _crown.ToolTip = Loc.GetString("wg-mentor-crown-option-tooltip");
        _crown.OnToggled += args => CrownToggled?.Invoke(args.Pressed);
        _sound.Text = Loc.GetString("wg-mhelp-sound-option");
        _sound.OnToggled += args => SoundToggled?.Invoke(args.Pressed);
        _showStaff.Text = Loc.GetString("wg-mhelp-show-staff-option");
        _showStaff.ToolTip = Loc.GetString("wg-mhelp-show-staff-option-tooltip");
        _showStaff.OnToggled += args => ShowStaffToggled?.Invoke(args.Pressed);

        page.AddChild(_duty);
        page.AddChild(_startOff);
        page.AddChild(_crown);
        page.AddChild(_sound);
        page.AddChild(_showStaff);
        return Dark(page);
    }

    private Control BuildQueue()
    {
        // The list on the left: search, filters, then the questions grouped by who has them.
        var left = Column();
        left.MinWidth = 240;
        left.SizeFlagsStretchRatio = 1;
        _search.PlaceHolder = Loc.GetString("wg-mhelp-queue-search");
        _search.OnTextChanged += _ => RefreshQueue();
        left.AddChild(_search);
        var filters = Row();
        filters.SeparationOverride = 0;
        _filterClosed.Pressed = true;
        foreach (var filter in new[] { _filterMine, _filterWaiting, _filterClosed })
        {
            filter.OnToggled += _ => RefreshQueue();
            filters.AddChild(filter);
        }

        left.AddChild(filters);
        left.AddChild(new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Children = { _queue },
        });

        // The middle: the conversation, the reply box under it, and the tools to answer with.
        var middle = Column();
        middle.MinWidth = 260;
        middle.HorizontalExpand = true;
        middle.SizeFlagsStretchRatio = 2;
        middle.Margin = new Thickness(4, 0);
        _pickHint.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-mhelp-pick-hint")), Color.Gray);
        middle.AddChild(_pickHint);
        middle.AddChild(_chat);
        _mineNote.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-mhelp-mine-note")), Color.Gray);
        middle.AddChild(_mineNote);

        _ticketReplyRow.SeparationOverride = 0;
        _ticketReply.PlaceHolder = Loc.GetString("wg-mhelp-reply-placeholder");
        _ticketReply.OnTextEntered += _ => ReplyTicket();
        _ticketReply.OnTextChanged += args => SetTicketTyping(args.Text.Length > 0);
        _ticketReplyRow.AddChild(_ticketReply);
        _ticketReplyRow.AddChild(Button("wg-mhelp-reply", ReplyTicket, "OpenLeft"));
        middle.AddChild(_ticketReplyRow);
        middle.AddChild(BuildTools());

        // The right: the question, then what can be done with it.
        _sideColumn.AddChild(Heading("wg-mhelp-section-question", top: false));
        _sideColumn.AddChild(_headerTitle);
        _sideColumn.AddChild(_headerName);
        _sideColumn.AddChild(_headerTags);

        _claim.OnPressed += _ => ActOnSelected(MentorHelpAction.Claim);
        _unclaim.OnPressed += _ => ActOnSelected(MentorHelpAction.Unclaim);
        _resolve.OnConfirmed += _ => ActOnSelected(MentorHelpAction.Resolve);
        _escalate.OnConfirmed += _ => ActOnSelected(MentorHelpAction.Escalate);
        _reopen.OnPressed += _ => ActOnSelected(MentorHelpAction.Reopen);
        _actionGrid.Margin = new Thickness(0, 4, 0, 0);
        _actionGrid.AddChild(_claim);
        _actionGrid.AddChild(_unclaim);
        _actionGrid.AddChild(_resolve);
        _actionGrid.AddChild(_escalate);
        _actionGrid.AddChild(_reopen);
        _sideColumn.AddChild(_actionGrid);

        // Hand it on: a pick of who else may answer it, as the server lists them; nobody to pick says so.
        _handSection.AddChild(Heading("wg-mhelp-section-hand-over"));
        var handRow = Row();
        handRow.SeparationOverride = 0;
        handRow.AddChild(_handTo);
        _handToButton.Text = Loc.GetString("wg-mhelp-transfer");
        _handToButton.OnPressed += _ =>
        {
            if (_handTo.ItemCount > 0 && _handTo.SelectedMetadata is string target)
                ActOnSelected(MentorHelpAction.Transfer, target: target);
        };
        handRow.AddChild(_handToButton);
        _handSection.AddChild(handRow);
        _handToNone.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-mhelp-transfer-none")), Color.Gray);
        _handSection.AddChild(_handToNone);
        _sideColumn.AddChild(_handSection);

        _takeSection.AddChild(Heading("wg-mhelp-section-take-over"));
        var takeRow = Row();
        takeRow.SeparationOverride = 0;
        _note.PlaceHolder = Loc.GetString("wg-mhelp-take-over-note");
        _note.ToolTip = Loc.GetString("wg-mhelp-take-over-note");
        takeRow.AddChild(_note);
        takeRow.AddChild(Button("wg-mhelp-take-over", () => ActOnSelected(MentorHelpAction.TakeOver, note: _note.Text), "OpenLeft"));
        _takeSection.AddChild(takeRow);
        _sideColumn.AddChild(_takeSection);

        _sideColumn.AddChild(BuildVisitSection());

        // Fixed columns either side of a middle that takes the rest. Split containers assert when the window is narrower
        // than their children's minimums, and a plain box lets the middle's text push the right column off the window.
        var split = new MentorColumns(left, middle, _side) { HorizontalExpand = true, VerticalExpand = true };

        var page = Column();
        page.Margin = new Thickness(4);
        page.VerticalExpand = true;
        page.AddChild(_offDuty);
        _offDuty.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-mhelp-off-duty-hint")), Color.Gray);
        page.AddChild(split);
        return Dark(page);
    }

    /// <summary>The responder's tools under the reply box: canned answers, guidebook and setting links, and the answer editor.</summary>
    private Control BuildTools()
    {
        var row = Row();
        row.SeparationOverride = 0;
        _cannedPick.ToolTip = Loc.GetString("wg-mhelp-canned");
        _cannedPick.OnItemSelected += args =>
        {
            _cannedSelected = args.Id;
            FillCannedEditor();
        };
        row.AddChild(_cannedPick);
        _cannedNone.Text = Loc.GetString("wg-mhelp-canned-none");
        row.AddChild(_cannedNone);
        _cannedInsert.Text = Loc.GetString("wg-mhelp-canned-insert");
        _cannedInsert.ToolTip = Loc.GetString("wg-mhelp-canned-insert-tooltip");
        _cannedInsert.OnPressed += _ => InsertCanned();
        row.AddChild(_cannedInsert);
        row.AddChild(LinkButton("wg-mhelp-guide-button", "wg-mhelp-guide-link", "OpenBoth", () => OpenGuidePicker(LinkInReply)));
        row.AddChild(LinkButton("wg-mhelp-setting-button", "wg-mhelp-setting-link", "OpenBoth", () => OpenSettingPicker(LinkInReply)));
        _cannedEdit.Text = Loc.GetString("wg-mhelp-canned-edit");
        _cannedEdit.ToolTip = Loc.GetString("wg-mhelp-canned-edit-tooltip");
        _cannedEdit.OnToggled += args =>
        {
            _cannedEditor.Visible = args.Pressed;
            FillCannedEditor();
        };
        row.AddChild(_cannedEdit);
        _tools.AddChild(row);

        _cannedTitle.PlaceHolder = Loc.GetString("wg-mhelp-canned-title");
        _cannedText.PlaceHolder = Loc.GetString("wg-mhelp-canned-text");
        _cannedGuide.PlaceHolder = Loc.GetString("wg-mhelp-canned-guide");
        _cannedEditor.AddChild(_cannedTitle);
        _cannedEditor.AddChild(_cannedText);
        _cannedEditor.AddChild(_cannedGuide);
        var editRow = Row();
        editRow.SeparationOverride = 0;
        editRow.AddChild(Button("wg-mhelp-canned-new", () =>
        {
            _cannedEditing = 0;
            _cannedTitle.Text = string.Empty;
            _cannedText.Text = string.Empty;
            _cannedGuide.Text = string.Empty;
        }, "OpenRight"));
        editRow.AddChild(Button("wg-mhelp-canned-save", SaveCanned, "OpenBoth"));
        var delete = new WGWarnButton
        {
            Text = Loc.GetString("wg-mhelp-canned-delete"),
            Warning = Loc.GetString("wg-mhelp-canned-delete-warning"),
            ResetTime = ConfirmTime,
            StyleClasses = { "OpenLeft" },
        };
        delete.OnConfirmed += _ =>
        {
            if (_cannedEditing != 0)
                CannedDeleted?.Invoke(_cannedEditing);
        };
        editRow.AddChild(delete);
        _cannedEditor.AddChild(editRow);
        _cannedEditor.Visible = false;
        _cannedEditor.Margin = new Thickness(0, 4, 0, 0);
        _tools.AddChild(_cannedEditor);

        return _tools;
    }

    #endregion

    #region Updating

    private void UpdateOwn()
    {
        var own = _state.Own;
        var open = own is { Status: not MentorTicketStatus.Closed };

        // Beside a closed question the form waits behind a button, so the rating and Reopen come first.
        if (own == null || open)
            _askAnother = false;

        // Asking something else shows the form alone: the last question's chat and column come back with Back, and give
        // way to the new question once it is sent.
        _form.Visible = own == null || !open && _askAnother;
        _newQuestion.Visible = own != null && !open && !_askAnother;
        _askBack.Visible = own != null && _askAnother;
        _noneOnDuty.Visible = _state.MentorsOnDuty == 0;
        _ownBox.Visible = own != null && !_askAnother;
        _ownSide.Visible = own != null && !_askAnother;
        if (own == null)
        {
            _ownChat.Clear();
            return;
        }

        _ownTitle.Text = Loc.GetString("wg-mhelp-header", ("id", own.Id), ("state", StateName(own.Status, own.CloseReason)));
        _ownTitle.ToolTip = _ownTitle.Text;
        _ownStatus.SetMessage(FormattedMessage.FromUnformatted(own.Status switch
        {
            MentorTicketStatus.Waiting => Loc.GetString(_state.MentorsOnDuty == 0 ? "wg-mhelp-none-on-duty" : "wg-mhelp-waiting"),
            MentorTicketStatus.Claimed => Loc.GetString("wg-mhelp-claimed"),
            _ => Loc.GetString(ClosedStatus(own)),
        }), Color.Gray);

        _ownChat.SetLines(own.Id, own.Lines);
        _ownChat.SetTyping(open && own.ResponderTyping
            ? new[] { Loc.GetString("wg-mhelp-sender-mentor") }
            : Array.Empty<string>());

        // A reply to a question closed in the last few minutes reopens it, as in most help desks.
        _ownReplyRow.Visible = open || own.ReopenUntil != null;
        _ownReply.Placeholder = Loc.GetString(open ? "wg-mhelp-reply-placeholder" : "wg-mhelp-reply-reopen-placeholder");

        _end.Visible = open;
        // Waiting with nobody on duty: the way to Staff stays in reach, not only in the form.
        _ownStaff.Visible = own.Status == MentorTicketStatus.Waiting && _state.MentorsOnDuty == 0;
        _ownReopen.Visible = !open && own.ReopenUntil != null;
        _report.Visible = own.Answered && !own.Reported;
        _ownActions.Visible = _newQuestion.Visible || _end.Visible || _ownStaff.Visible || _ownReopen.Visible || _report.Visible;

        var reopenMinutes = own.ReopenUntil is { } until ? (int) Math.Ceiling((until - ServerNow()).TotalMinutes) : 0;
        _reopenHint.Visible = _ownReopen.Visible;
        _reopenHint.Text = Loc.GetString("wg-mhelp-reopen-hint", ("minutes", Math.Clamp(reopenMinutes, 1, 10)));
        _reopenHint.ToolTip = _reopenHint.Text;
        _rateBox.Visible = !open && own.Answered && !own.Rated;
        UpdateVisitBox(open);
    }

    private void UpdateSettings()
    {
        _duty.Visible = _state.IsMentor;
        _startOff.Visible = _state.IsMentor;
        _crown.Visible = _state.IsMentor;
        _sound.Visible = _state.IsMentor || _state.Responder;
        _duty.Pressed = _state.OnDuty;
        _startOff.Pressed = _state.StartOffDuty;
        _crown.Pressed = _state.ShowCrown;
        _sound.Pressed = _state.Sound;
        _showStaff.Visible = _state.Staff;
        _showStaff.Pressed = _state.ShowStaff;
    }

    /// <summary>Redraws the list after a search or filter change.</summary>
    private void RefreshQueue()
    {
        _queueKey = null;
        UpdateQueue();
    }

    private void UpdateQueue()
    {
        _offDuty.Visible = _state.IsMentor && !_state.Responder;
        FillCannedList();
        FillQueueList();

        var selected = SelectedTicket();
        if (selected == null)
            _selected = null;

        // Drafts for questions no longer listed go with them.
        foreach (var gone in _drafts.Keys.Where(id => _state.Tickets.All(t => t.Id != id)).ToList())
        {
            _drafts.Remove(gone);
        }

        var open = selected is { Status: not MentorTicketStatus.Closed };
        var answering = open && !selected!.Mine;
        _pickHint.Visible = selected == null && _state.Tickets.Any();
        _chat.Visible = selected != null;
        _mineNote.Visible = selected is { Mine: true };
        _ticketReplyRow.Visible = answering;
        _tools.Visible = answering;
        _side.Visible = selected != null;

        if (selected == null)
        {
            _chat.Clear();
            _actionsTicket = null;
            return;
        }

        var state = StateName(selected.Status, selected.CloseReason);
        _headerTitle.Text = selected.ClaimedBy != null && selected.Status != MentorTicketStatus.Closed
            ? Loc.GetString("wg-mhelp-header-claimed", ("id", selected.Id), ("state", state), ("mentor", selected.ClaimedBy))
            : Loc.GetString("wg-mhelp-header", ("id", selected.Id), ("state", state));
        _headerTitle.ToolTip = _headerTitle.Text;
        _headerName.Text = selected.Mine
            ? Loc.GetString("wg-mhelp-queue-mine")
            : selected.AskerUsername != null
                ? Loc.GetString("wg-mhelp-asker-with-username", ("asker", Asker(selected)), ("username", selected.AskerUsername))
                : Asker(selected);
        _headerName.ToolTip = _headerName.Text;
        _headerTags.Text = QueueTags(selected);
        _headerTags.ToolTip = selected.Crew ? $"{_headerTags.Text}\n{Loc.GetString("wg-mhelp-tag-crew-hint")}" : _headerTags.Text;

        _chat.SetLines(selected.Id, selected.Lines);
        _chat.SetTyping(selected.Typing);
        FillActions(selected);
    }

    /// <summary>The list on the left, grouped like the staff ticket panel. Rebuilt only when what it shows changes.</summary>
    private void FillQueueList()
    {
        var search = _search.Text.Trim();
        var shown = _state.Tickets.Where(t => Matches(t, search)).ToList();
        var groups = new (string Title, List<MentorHelpTicketView> Tickets)[]
        {
            ("wg-mhelp-group-waiting", Sorted(shown.Where(t => !t.Mine && t.Status != MentorTicketStatus.Closed && t.ClaimedBy == null))),
            ("wg-mhelp-group-yours", Sorted(shown.Where(t => !t.Mine && t.Status != MentorTicketStatus.Closed && t.ClaimedByMe))),
            ("wg-mhelp-group-claimed", Sorted(shown.Where(t => !t.Mine && t.Status != MentorTicketStatus.Closed && t.ClaimedBy != null && !t.ClaimedByMe))),
            ("wg-mhelp-group-own", Sorted(shown.Where(t => t.Mine))),
            ("wg-mhelp-group-closed", shown.Where(t => !t.Mine && t.Status == MentorTicketStatus.Closed).OrderByDescending(t => t.OpenedAt).ToList()),
        };

        var key = string.Join("|", groups.SelectMany(g => g.Tickets).Select(t => $"{t.Id}:{t.Id == _selected}:{QueueName(t)}:{QueueTags(t)}:{t.Status}"));
        if (key == _queueKey)
            return;

        _queueKey = key;
        _queue.RemoveAllChildren();
        if (shown.Count == 0)
        {
            _queue.AddChild(new RichTextLabel
            {
                Margin = new Thickness(4),
                Text = Loc.GetString(_state.Tickets.Any() ? "wg-mhelp-queue-filtered" : "wg-mhelp-queue-empty"),
            });
            return;
        }

        foreach (var (title, tickets) in groups)
        {
            if (tickets.Count == 0)
                continue;

            _queue.AddChild(new Label
            {
                Text = Loc.GetString("wg-mhelp-group", ("title", Loc.GetString(title)), ("count", tickets.Count)),
                StyleClasses = { "LabelSubText" },
                Margin = new Thickness(4, 6, 0, 0),
                ClipText = true,
            });

            foreach (var ticket in tickets)
            {
                _queue.AddChild(QueueRow(ticket));
            }
        }
    }

    /// <summary>One question in the list: number and asker, then its tags; the tooltip has the tags in full.</summary>
    private Control QueueRow(MentorHelpTicketView ticket)
    {
        var entry = new ContainerButton
        {
            ToggleMode = true,
            Pressed = ticket.Id == _selected,
            HorizontalExpand = true,
            ToolTip = ticket.Crew
                ? $"{QueueTags(ticket)}\n{Loc.GetString("wg-mhelp-tag-crew-hint")}"
                : QueueTags(ticket),
        };
        entry.AddStyleClass(ListContainer.StyleClassListContainerButton);

        var text = Column();
        text.SeparationOverride = 0;
        text.Margin = new Thickness(6, 2);
        text.AddChild(new Label
        {
            Text = $"{Loc.GetString("wg-mhelp-number", ("id", ticket.Id))} {QueueName(ticket)}",
            ClipText = true,
            FontColorOverride = ticket.Status == MentorTicketStatus.Closed
                ? Color.Gray
                : ticket.ClaimedBy == null && !ticket.Mine ? WaitingColor : (Color?) null,
        });
        text.AddChild(new Label { Text = QueueTags(ticket), ClipText = true, StyleClasses = { "LabelSubText" } });
        entry.AddChild(text);

        var id = ticket.Id;
        entry.OnPressed += _ =>
        {
            SelectTicket(id);
            // Rebuild even when it was already selected, so a second click doesn't leave it unhighlighted.
            RefreshQueue();
        };
        return entry;
    }

    private bool Matches(MentorHelpTicketView ticket, string search)
    {
        if (!_filterClosed.Pressed && ticket.Status == MentorTicketStatus.Closed)
            return false;
        if (_filterMine.Pressed && !ticket.ClaimedByMe)
            return false;
        if (_filterWaiting.Pressed && (ticket.ClaimedBy != null || ticket.Mine || ticket.Status == MentorTicketStatus.Closed))
            return false;
        if (search.Length == 0)
            return true;

        return ticket.Id.ToString() == search.TrimStart('#')
               || ticket.Asker.Contains(search, StringComparison.CurrentCultureIgnoreCase)
               || (ticket.AskerUsername?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
               || (ticket.ClaimedBy?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false);
    }

    /// <summary>New players first, then oldest first.</summary>
    private static List<MentorHelpTicketView> Sorted(IEnumerable<MentorHelpTicketView> tickets)
    {
        return tickets.OrderByDescending(t => t.Newbie).ThenBy(t => t.OpenedAt).ToList();
    }

    /// <summary>
    /// The action column for the selected question. Buttons that don't apply are disabled, as on the staff ticket
    /// panel; sections that can't apply at all are hidden.
    /// </summary>
    private void FillActions(MentorHelpTicketView ticket)
    {
        if (_actionsTicket != ticket.Id)
        {
            _actionsTicket = ticket.Id;
            ResetConfirm(_resolve);
            ResetConfirm(_escalate);
        }

        var open = ticket.Status != MentorTicketStatus.Closed;
        var mayHold = ticket.ClaimedBy == null || ticket.ClaimedByMe || _state.Staff;
        _actionGrid.Visible = !ticket.Mine;

        SetEnabled(_claim, open && ticket.ClaimedBy == null);
        _unclaim.Text = Loc.GetString(ticket.ClaimedBy != null && !ticket.ClaimedByMe ? "wg-mhelp-unclaim-staff" : "wg-mhelp-unclaim");
        SetEnabled(_unclaim, open && ticket.ClaimedBy != null && (ticket.ClaimedByMe || _state.Staff));
        SetEnabled(_resolve, open && mayHold);
        SetEnabled(_escalate, open && mayHold);
        SetEnabled(_reopen, !open && ticket.ReopenUntil != null);

        _handSection.Visible = !ticket.Mine && open && mayHold;
        if (_handSection.Visible)
            FillHandTo(ticket);

        _takeSection.Visible = !ticket.Mine && open && ticket.ClaimedBy != null && !ticket.ClaimedByMe;
        FillVisitActions(ticket);
    }

    /// <summary>The names the ticket can go to, keeping the one picked if it is still there.</summary>
    private void FillHandTo(MentorHelpTicketView ticket)
    {
        // SelectedMetadata throws on an empty list.
        var picked = _handTo.ItemCount > 0 ? _handTo.SelectedMetadata as string : null;
        _handTo.Clear();
        for (var i = 0; i < ticket.HandTo.Count; i++)
        {
            _handTo.AddItem(ticket.HandTo[i], i);
            _handTo.SetItemMetadata(i, ticket.HandTo[i]);
        }

        var any = ticket.HandTo.Count > 0;
        var keep = picked != null ? ticket.HandTo.IndexOf(picked) : -1;
        if (any)
            _handTo.SelectId(keep >= 0 ? keep : 0);

        _handTo.Visible = any;
        _handToButton.Visible = any;
        _handToNone.Visible = !any;
    }

    /// <summary>Guidebook pages that might answer the question being typed.</summary>
    private void UpdateSuggestions()
    {
        _suggestions.RemoveAllChildren();
        var found = MentorGuideLinks.Suggest(_question.Text, _prototypes);
        if (found.Count == 0)
            return;

        _suggestions.AddChild(new Label { Text = Loc.GetString("wg-mhelp-guide-suggestions"), StyleClasses = { "LabelSubText" }, ClipText = true });
        var row = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4 };
        foreach (var entry in found)
        {
            var id = new ProtoId<GuideEntryPrototype>(entry.ID);
            var button = new Button { Text = Loc.GetString(entry.Name), ClipText = true, MaxWidth = 220 };
            button.OnPressed += _ => _ui.GetUIController<GuidebookUIController>().OpenGuidebook(selected: id);
            row.AddChild(button);
        }

        _suggestions.AddChild(row);
    }

    /// <summary>Guidebook and Setting under the asker's text box, as the responder has under the reply box.</summary>
    private Control LinkButtons(WGComposer composer)
    {
        void Insert(string token)
        {
            composer.Text = WithLink(composer.Text, token);
            composer.FocusEditor();
        }

        var row = Row();
        row.SeparationOverride = 0;
        row.AddChild(LinkButton("wg-mhelp-guide-button", "wg-mhelp-guide-link", "OpenRight", () => OpenGuidePicker(Insert)));
        row.AddChild(LinkButton("wg-mhelp-setting-button", "wg-mhelp-setting-link", "OpenLeft", () => OpenSettingPicker(Insert)));
        return row;
    }

    private static Button LinkButton(string text, string tooltip, string style, Action pressed)
    {
        var button = Button(text, pressed, style);
        button.ToolTip = Loc.GetString(tooltip);
        return button;
    }

    private void LinkInReply(string token)
    {
        _ticketReply.Text = WithLink(_ticketReply.Text, token);
        _ticketReply.GrabKeyboardFocus();
    }

    private static string WithLink(string text, string token)
    {
        return $"{text.TrimEnd()} {token}".TrimStart();
    }

    /// <summary>Picks a guidebook page with the staff ticket panel's picker; its link goes into the message being written.</summary>
    private void OpenGuidePicker(Action<string> insert)
    {
        _guidePicker?.Close();
        _guidePicker = new WGGuidePickerWindow("wg-mhelp-guide-pick-hint");
        _guidePicker.Picked += id => insert(MentorGuideLinks.TokenFor(id));
        _guidePicker.OpenCentered();
    }

    /// <summary>Picks a setting the same way; its link opens Options on it.</summary>
    private void OpenSettingPicker(Action<string> insert)
    {
        _settingPicker?.Close();
        _settingPicker = new WGSettingPickerWindow("wg-mhelp-setting-pick-hint");
        _settingPicker.Picked += key => insert(MentorGuideLinks.SettingTokenFor(key));
        _settingPicker.OpenCentered();
    }

    /// <summary>The canned answers dropdown, searchable. Rebuilt only when the answers change.</summary>
    private void FillCannedList()
    {
        _cannedEdit.Visible = _state.CanEditCanned;
        if (!_state.CanEditCanned)
            _cannedEditor.Visible = false;

        var key = string.Join("|", _state.Canned.Select(a => $"{a.Id}:{a.Title}"));
        if (key == _cannedKey)
            return;

        _cannedKey = key;
        _cannedPick.Clear();
        var sorted = _state.Canned.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var answer in sorted)
        {
            _cannedPick.AddItem(answer.Title, answer.Id);
        }

        if (SelectedCanned() == null)
            _cannedSelected = sorted.Count > 0 ? sorted[0].Id : 0;

        if (_cannedSelected != 0)
            _cannedPick.SelectId(_cannedSelected);

        var any = _state.Canned.Count > 0;
        _cannedPick.Visible = any;
        _cannedInsert.Visible = any;
        _cannedNone.Visible = !any;
    }

    private MentorCannedAnswer? SelectedCanned()
    {
        return _state.Canned.FirstOrDefault(a => a.Id == _cannedSelected);
    }

    private void InsertCanned()
    {
        if (SelectedCanned() is not { } answer)
            return;

        var text = answer.GuideEntry != null ? $"{answer.Text} {MentorGuideLinks.TokenFor(answer.GuideEntry)}" : answer.Text;
        _ticketReply.Text = $"{_ticketReply.Text.TrimEnd()} {text}".TrimStart();
    }

    /// <summary>Loads the picked answer into the editor; from then on Save and Delete act on that answer's id.</summary>
    private void FillCannedEditor()
    {
        var answer = SelectedCanned();
        _cannedEditing = answer?.Id ?? 0;
        _cannedTitle.Text = answer?.Title ?? string.Empty;
        _cannedText.Text = answer?.Text ?? string.Empty;
        _cannedGuide.Text = answer?.GuideEntry ?? string.Empty;
    }

    private void SaveCanned()
    {
        CannedSaved?.Invoke(new MentorCannedAnswer
        {
            Id = _cannedEditing,
            Title = _cannedTitle.Text,
            Text = _cannedText.Text,
            GuideEntry = _cannedGuide.Text.Trim().Length > 0 ? _cannedGuide.Text.Trim() : null,
        });
    }

    private void SetOwnTyping(bool typing)
    {
        if (typing == _ownTyping && (!typing || DateTime.UtcNow - _typingSentAt < TypingRenew))
            return;

        _ownTyping = typing;
        _typingSentAt = DateTime.UtcNow;
        TypingChanged?.Invoke(null, typing);
    }

    private void SetTicketTyping(bool typing)
    {
        if (_selected is not { } id)
            return;

        if (typing && _typingTicket == id && DateTime.UtcNow - _typingSentAt < TypingRenew || !typing && _typingTicket == null)
            return;

        if (typing)
        {
            // Typing in another question first stops the mark in the last one.
            if (_typingTicket != id)
                StopTicketTyping();

            _typingTicket = id;
            _typingSentAt = DateTime.UtcNow;
            TypingChanged?.Invoke(id, true);
        }
        else
        {
            StopTicketTyping();
        }
    }

    /// <summary>Tells the server the responder stopped typing in the ticket they were typing in.</summary>
    private void StopTicketTyping()
    {
        if (_typingTicket is not { } id)
            return;

        _typingTicket = null;
        TypingChanged?.Invoke(id, false);
    }

    /// <summary>
    /// Switches the selected ticket: the draft and typing mark stay with the ticket they belong to, and the new
    /// ticket's own draft comes back.
    /// </summary>
    private void SelectTicket(int id)
    {
        if (_selected == id)
            return;

        StopTicketTyping();
        if (_selected is { } previous)
        {
            if (_ticketReply.Text.Length > 0)
                _drafts[previous] = _ticketReply.Text;
            else
                _drafts.Remove(previous);
        }

        _selected = id;
        _ticketReply.Text = _drafts.Remove(id, out var draft) ? draft : string.Empty;
        _note.Text = string.Empty;
    }

    private MentorHelpTicketView? SelectedTicket()
    {
        return _selected is { } id ? _state.Tickets.FirstOrDefault(t => t.Id == id) : null;
    }

    private static string QueueName(MentorHelpTicketView ticket)
    {
        return ticket.Mine ? Loc.GetString("wg-mhelp-queue-mine") : Asker(ticket);
    }

    /// <summary>
    /// A question's tags, the wait first so it is the last to be clipped. A closed question shows no wait, since its
    /// waiting is over, but whether the asker found it helpful.
    /// </summary>
    private string QueueTags(MentorHelpTicketView ticket)
    {
        var parts = new List<string>();
        if (ticket.Status != MentorTicketStatus.Closed)
        {
            var minutes = Math.Max(0, (int) (ServerNow() - ticket.OpenedAt).TotalMinutes);
            parts.Add(Loc.GetString("wg-mhelp-waited", ("minutes", minutes)));
        }

        if (ticket.Status == MentorTicketStatus.Closed)
        {
            parts.Add(Loc.GetString("wg-mhelp-tag-closed"));
            if (ticket.Rating is { } rating)
                parts.Add(Loc.GetString(rating > 0 ? "wg-mhelp-tag-helpful" : "wg-mhelp-tag-unhelpful"));
            else if (ticket.Lines.Any(l => l.Role is MentorSenderRole.Mentor or MentorSenderRole.Staff))
                parts.Add(Loc.GetString("wg-mhelp-tag-unrated"));
        }
        else if (ticket.ClaimedByMe)
            parts.Add(Loc.GetString("wg-mhelp-tag-yours"));
        else if (ticket.ClaimedBy != null)
            parts.Add(Loc.GetString("wg-mhelp-tag-claimed"));

        if (ticket.Newbie)
            parts.Add(Loc.GetString("wg-mhelp-tag-newbie"));

        if (ticket.Secret)
            parts.Add(Loc.GetString("wg-mhelp-tag-secret"));

        if (ticket.Crew)
            parts.Add(Loc.GetString("wg-mhelp-tag-crew"));

        if (ticket.Topic != null)
            parts.Add(Loc.GetString($"wg-mhelp-topic-{ticket.Topic}"));

        if (ticket.Typing.Count > 0)
            parts.Add(Loc.GetString("wg-mhelp-tag-typing"));

        return string.Join(Loc.GetString("wg-mhelp-tag-separator"), parts);
    }

    /// <summary>The server's time now, by this PC's clock and the offset the server's updates measured.</summary>
    private DateTime ServerNow()
    {
        return DateTime.UtcNow + _state.ClockOffset;
    }

    private static string Asker(MentorHelpTicketView ticket)
    {
        return Loc.GetString(ticket.AskerInLobby ? "wg-mhelp-asker-lobby" : "wg-mhelp-asker", ("character", ticket.Asker));
    }

    /// <summary>Why the asker's question closed. A close they didn't make says so for as long as the question shows.</summary>
    private static string ClosedStatus(MentorHelpPlayerTicket ticket)
    {
        return ticket.CloseReason switch
        {
            MentorCloseReason.Resolved => "wg-mhelp-resolved",
            MentorCloseReason.Fallback => "wg-mhelp-closed-fallback",
            MentorCloseReason.Escalated => "wg-mhelp-escalated-player",
            MentorCloseReason.Idle => ticket.Answered ? "wg-mhelp-idle-closed-answered" : "wg-mhelp-idle-closed",
            _ => "wg-mhelp-closed",
        };
    }

    private static string StateName(MentorTicketStatus status, MentorCloseReason? reason)
    {
        return Loc.GetString(status switch
        {
            MentorTicketStatus.Waiting => "wg-mhelp-state-waiting",
            MentorTicketStatus.Claimed => "wg-mhelp-state-claimed",
            _ when reason == MentorCloseReason.Resolved => "wg-mhelp-state-answered",
            _ => "wg-mhelp-state-closed",
        });
    }

    #endregion

    #region Input

    /// <summary>Whether this text was just sent and is still waiting for the server, so a second press doesn't send it twice.</summary>
    private bool JustSent(string? sent, string text)
    {
        return sent == text && DateTime.UtcNow - _sentAt < ResendTime;
    }

    private void Ask()
    {
        var text = _question.Text.Trim();
        if (text.Length == 0 || JustSent(_sentQuestion, text))
            return;

        var topic = _topic.SelectedId >= 0 && _topic.SelectedId < MentorHelpTopics.All.Length
            ? MentorHelpTopics.All[_topic.SelectedId]
            : null;

        OpenPressed?.Invoke(text, topic, _secret.Pressed);
        _sentQuestion = text;
        _sentQuestionAfter = _state.Own?.Id;
        _sentAt = DateTime.UtcNow;
    }

    private void ReplyOwn()
    {
        var text = _ownReply.Text.Trim();
        if (text.Length == 0 || JustSent(_sentOwnReply, text))
            return;

        PostPressed?.Invoke(null, text);
        _sentOwnReply = text;
        _sentOwnReplyLines = _state.Own?.Lines.Count(l => l.Own) ?? 0;
        _sentAt = DateTime.UtcNow;
        _ownTyping = false;
    }

    private void ReplyTicket()
    {
        var text = _ticketReply.Text.Trim();
        if (text.Length == 0 || _selected is not { } id
            || _sentTicketReply is { } sent && sent.Ticket == id && JustSent(sent.Text, text))
        {
            return;
        }

        PostPressed?.Invoke(id, text);
        _sentTicketReply = (id, text, SelectedTicket()?.Lines.Count(l => l.Own) ?? 0);
        _sentAt = DateTime.UtcNow;
        _typingTicket = null;
    }

    private void Rate(bool up)
    {
        var comment = _rateComment.Text.Trim();
        PlayerActionPressed?.Invoke(MentorHelpPlayerAction.Rate, up, comment.Length > 0 ? comment : null);
        _sentRating = comment;
    }

    /// <summary>Clears each box whose text the server's update shows arrived: a new question, a new own line, the rating.</summary>
    private void ConfirmSent(MentorHelpWindowState state)
    {
        var own = state.Own;
        if (_sentQuestion != null && own is { Status: not MentorTicketStatus.Closed } && own.Id != _sentQuestionAfter)
        {
            if (_question.Text.Trim() == _sentQuestion)
            {
                _question.Text = string.Empty;
                _secret.Pressed = false;
            }

            _sentQuestion = null;
        }

        if (_sentOwnReply != null && own != null && own.Lines.Count(l => l.Own) > _sentOwnReplyLines)
        {
            if (_ownReply.Text.Trim() == _sentOwnReply)
                _ownReply.Text = string.Empty;

            _sentOwnReply = null;
        }

        if (_sentTicketReply is { } sent && state.Tickets.FirstOrDefault(t => t.Id == sent.Ticket) is { } ticket
            && ticket.Lines.Count(l => l.Own) > sent.Lines)
        {
            if (_selected == sent.Ticket && _ticketReply.Text.Trim() == sent.Text)
                _ticketReply.Text = string.Empty;
            else if (_drafts.TryGetValue(sent.Ticket, out var draft) && draft.Trim() == sent.Text)
                _drafts.Remove(sent.Ticket);

            _sentTicketReply = null;
        }

        if (_sentRating != null && own is { Rated: true })
        {
            if (_rateComment.Text.Trim() == _sentRating)
                _rateComment.Text = string.Empty;

            _sentRating = null;
        }
    }

    /// <summary>Redraws the waiting and reopen times now and then, as the clock moves without any update.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var now = DateTime.UtcNow;
        if (now < _nextClockRedraw)
            return;

        _nextClockRedraw = now + ClockRedraw;
        UpdateOwn();
        UpdateQueue();
    }

    private void ActOnSelected(MentorHelpAction action, string? note = null, string? target = null)
    {
        if (SelectedTicket() is not { } ticket)
            return;

        ActionPressed?.Invoke(ticket.Id, action, note, target);
        _note.Text = string.Empty;
    }

    #endregion

    #region Controls

    private static BoxContainer Column()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    }

    private static BoxContainer Row()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
    }

    private static GridContainer Grid(int columns)
    {
        return new GridContainer { Columns = columns, HorizontalExpand = true };
    }

    /// <summary>A page on the dark background the staff ticket panel uses.</summary>
    private static Control Dark(Control content)
    {
        return new PanelContainer { StyleClasses = { "BackgroundDark" }, VerticalExpand = true, Children = { content } };
    }

    /// <summary>
    /// The scrolling column on the right of a page. Its scrollbar's room is kept and every line is a single clipped
    /// label, so nothing re-wraps under the buttons. The buttons take a row each: two to a row cut off their text.
    /// </summary>
    private static ScrollContainer SideColumn(BoxContainer column)
    {
        return new ScrollContainer
        {
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            MinWidth = 260,
            VerticalExpand = true,
            SizeFlagsStretchRatio = 1,
            Children = { column },
        };
    }

    private static BoxContainer SideBox()
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(6, 0, 4, 4),
            SeparationOverride = 2,
        };
    }

    private static Label Heading(string text, bool top = true)
    {
        return new Label
        {
            Text = Loc.GetString(text),
            StyleClasses = { "LabelHeading" },
            Margin = new Thickness(0, top ? 8 : 0, 0, 0),
            ClipText = true,
        };
    }

    /// <summary>One clipped line in a side column; the whole text goes in its tooltip.</summary>
    private static Label Line(bool sub = false)
    {
        var label = new Label { ClipText = true, HorizontalExpand = true, MouseFilter = MouseFilterMode.Stop };
        if (sub)
            label.AddStyleClass("LabelSubText");

        return label;
    }

    private static Button Filter(string text, string tooltip, string style)
    {
        return new Button
        {
            Text = Loc.GetString(text),
            ToolTip = Loc.GetString(tooltip),
            ToggleMode = true,
            ClipText = true,
            HorizontalExpand = true,
            StyleClasses = { style },
        };
    }

    private static Button GridButton(string text, string? tooltip, Action? pressed = null)
    {
        var button = new Button
        {
            Text = Loc.GetString(text),
            ToolTip = tooltip != null ? Loc.GetString(tooltip) : null,
            ClipText = true,
            HorizontalExpand = true,
            StyleClasses = { "OpenBoth" },
        };
        if (pressed != null)
            button.OnPressed += _ => pressed();

        return button;
    }

    /// <summary>
    /// A composer for the Ask tab: Enter sends and Shift+Enter starts a new line. It has no emphasis buttons or preview,
    /// since Mentor Help shows messages as plain text.
    /// </summary>
    private static WGComposer Composer(float height)
    {
        var composer = new WGComposer
        {
            EnterSends = true,
            ShowPreview = false,
            MaxLength = MentorHelpLimits.MaxLength,
            VerticalExpand = false,
            Hint = Loc.GetString("wg-mhelp-composer-hint"),
        };
        composer.Toolbar.Visible = false;
        // Darker than the page, so it reads as a box to type in under any interface style.
        composer.Frame.PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.Black.WithAlpha(0.45f),
            BorderColor = Color.White.WithAlpha(0.12f),
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 6,
            ContentMarginRightOverride = 4,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };
        composer.Editor.MinHeight = height;
        return composer;
    }

    /// <summary>A grid button that shows a warning and asks for a second press before it acts.</summary>
    private static WGWarnButton GridConfirm(string text, string warning, string tooltip)
    {
        return new WGWarnButton
        {
            Text = Loc.GetString(text),
            Warning = Loc.GetString(warning),
            ToolTip = Loc.GetString(tooltip),
            ResetTime = ConfirmTime,
            ClipText = true,
            HorizontalExpand = true,
            StyleClasses = { "OpenBoth" },
        };
    }

    private static Button Button(string text, Action pressed, string? style = null)
    {
        var button = new Button { Text = Loc.GetString(text) };
        if (style != null)
            button.AddStyleClass(style);

        button.OnPressed += _ => pressed();
        return button;
    }

    /// <summary>
    /// Lets a dropdown's picked text clip: the engine's label asks for its full width, which a split can't always give.
    /// The label sits in the button's one row of children.
    /// </summary>
    private static void ClipPicked(OptionButton dropdown)
    {
        foreach (var row in dropdown.Children)
        {
            foreach (var child in row.Children)
            {
                if (child is Label label)
                    label.ClipText = true;
            }
        }
    }

    /// <summary>Enables or disables a button; a confirm button half-way through its two presses is left alone.</summary>
    private static void SetEnabled(Button button, bool enabled)
    {
        if (button is WGWarnButton { IsArmed: true } confirm)
        {
            if (enabled)
                return;

            ResetConfirm(confirm);
        }

        button.Disabled = !enabled;
    }

    /// <summary>Forgets a first press, so the next question doesn't inherit it.</summary>
    private static void ResetConfirm(WGWarnButton button)
    {
        button.Disarm();
    }

    #endregion
}
