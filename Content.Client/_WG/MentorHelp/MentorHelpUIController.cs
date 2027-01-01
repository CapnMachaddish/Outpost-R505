using System.Linq;
using Content.Client._WG.Mentors;
using Content.Client.Administration.Managers;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.Mentors;
using Content.Shared._WG.MentorCritters;
using Content.Shared._WG.MentorObserve;
using Content.Client._WG.MentorObserve;
using Robust.Shared.Prototypes;
using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Client.Audio;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// Opens the Mentor Help window from the menu bar, the lobby and Shift+F1, keeps it in step with the server, and
/// marks the menu button when a reply or a new question arrives while the window is closed.
/// </summary>
[UsedImplicitly]
public sealed partial class MentorHelpUIController : UIController,
    IOnSystemChanged<WGClientMentorHelpSystem>,
    IOnSystemChanged<WGClientMentorSystem>,
    IOnSystemChanged<WGClientMentorObserveSystem>
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The ping is a loud file and plays with no distance or slider to soften it, so it is turned well down.</summary>
    private static readonly SoundSpecifier AlertSound =
        new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg", AudioParams.Default.WithVolume(-12f));

    [UISystemDependency] private AudioSystem? _audio = default!;

    private WGClientMentorHelpSystem? _help;
    private WGClientMentorSystem? _mentors;
    private WGClientMentorObserveSystem? _observe;

    /// <summary>The window while it is open.</summary>
    private MentorHelpWindow? _window;

    /// <summary>The window after it was closed, kept so drafts and the selected ticket are there when it opens again.</summary>
    private MentorHelpWindow? _closedWindow;

    /// <summary>A notice that came while the window was closed, shown once when it opens.</summary>
    private string? _lastNotice;

    /// <summary>
    /// A question sent from the ahelp and not yet seen in the player's ticket, put back if the server refuses it: the
    /// text, as the server stores it, and the ticket and its count of that line when it went.
    /// </summary>
    private (string Text, string Clean, int? Ticket, int Count)? _fromAHelp;

    private MenuButton? GameButton => UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.MentorHelpButton;

    public void OnSystemLoaded(WGClientMentorHelpSystem system)
    {
        _help = system;
        system.Changed += Refresh;
        system.OwnReply += OnOwnReply;
        system.QueueAlert += OnQueueAlert;
        system.Notice += OnNotice;
        system.HandOff += OnHandOff;

        CommandBinds.Builder
            .Bind(WGMentorHelpKeys.WGOpenMentorHelp, InputCmdHandler.FromDelegate(_ => Toggle()))
            .Register<MentorHelpUIController>();
    }

    public void OnSystemUnloaded(WGClientMentorHelpSystem system)
    {
        CommandBinds.Unregister<MentorHelpUIController>();
        system.Changed -= Refresh;
        system.OwnReply -= OnOwnReply;
        system.QueueAlert -= OnQueueAlert;
        system.Notice -= OnNotice;
        system.HandOff -= OnHandOff;
        _help = null;
        _lastNotice = null;
        _window?.Close();
        // The systems are rebuilt on reconnect; a kept window belongs to the old session.
        _closedWindow = null;
    }

    public void OnSystemLoaded(WGClientMentorSystem system)
    {
        _mentors = system;
        system.StatusChanged += Refresh;
        system.CountChanged += Refresh;
    }

    public void OnSystemUnloaded(WGClientMentorSystem system)
    {
        system.StatusChanged -= Refresh;
        system.CountChanged -= Refresh;
        _mentors = null;
    }

    public void OnSystemLoaded(WGClientMentorObserveSystem system)
    {
        _observe = system;
        system.Changed += Refresh;
        system.PromptArrived += OnPromptArrived;
    }

    public void OnSystemUnloaded(WGClientMentorObserveSystem system)
    {
        system.Changed -= Refresh;
        system.PromptArrived -= OnPromptArrived;
        _observe = null;
    }

    /// <summary>A new request opens the window on the Ask tab with a sound, once; closing it then leaves it closed.</summary>
    private void OnPromptArrived()
    {
        if (_window == null)
            Open();

        _window?.ShowAskTab();
        PlaySound();
    }

    /// <summary>The critters this player may join as: Mentors and Seniors on duty, and staff, while critters are on.</summary>
    private List<(string Id, string Name)> Critters()
    {
        var list = new List<(string Id, string Name)>();
        var allowed = _cfg.GetCVar(MentorObserveCVars.Critters)
                      && ((_help?.Staff ?? false) || _mentors is { IsMentor: true, Tier: not MentorTier.Trainee });
        if (!allowed)
            return list;

        foreach (var critter in _prototypes.EnumeratePrototypes<WGMentorCritterPrototype>().OrderBy(c => c.Priority))
        {
            list.Add((critter.ID, Loc.GetString("wg-mentor-critter-name", ("animal", Loc.GetString(critter.Animal)))));
        }

        return list;
    }

    /// <summary>Hooks up the menu bar button.</summary>
    public void LoadButton()
    {
        if (GameButton is not { } button)
            return;

        // Set here, so the menu bar XAML needs no namespace of ours.
        button.BoundKey = WGMentorHelpKeys.WGOpenMentorHelp;
        WGMenuButtonGlyph.Apply(button, "user-graduate", 22);
        button.OnPressed += ButtonPressed;
    }

    public void UnloadButton()
    {
        if (GameButton is { } button)
            button.OnPressed -= ButtonPressed;
    }

    /// <summary>Opens the window, or closes it if it is open.</summary>
    public void Toggle()
    {
        if (_window != null)
        {
            _window.Close();
            return;
        }

        Open();
    }

    public void Open()
    {
        if (_help == null)
            return;

        // A closed window is kept, with its drafts and selection, and shown again.
        if (_window == null && _closedWindow is { Disposed: false } kept)
        {
            _window = kept;
            _closedWindow = null;
        }

        if (_window == null)
        {
            var window = _window = new MentorHelpWindow();
            _window.OnClose += () =>
            {
                // A notice belongs to the moment it came; it isn't shown again when the kept window reopens.
                _closedWindow = window;
                _window = null;
                _lastNotice = null;
            };
            _window.OpenPressed += (text, topic, secret) => _help?.Open(text, topic, secret);
            _window.PostPressed += (ticket, text) => _help?.Post(ticket, text);
            _window.ActionPressed += (ticket, action, note, target) => _help?.Act(ticket, action, note, target);
            _window.PlayerActionPressed += (action, up, comment) => _help?.PlayerAct(action, up, comment);
            _window.AskStaffPressed += () => UIManager.GetUIController<AHelpUIController>().Open();
            _window.DutyToggled += onDuty => _mentors?.RequestDuty(onDuty);
            _window.StartOffDutyToggled += off => SaveCVar(MentorCVars.StartOffDuty, off);
            _window.CrownToggled += show => SaveCVar(MentorCVars.ShowCrown, show);
            _window.SoundToggled += on => SaveCVar(MentorHelpCVars.Sound, on);
            _window.ShowStaffToggled += on => SaveCVar(MentorHelpCVars.ShowStaff, on);
            _window.TypingChanged += (ticket, typing) => _help?.SetTyping(ticket, typing);
            _window.CannedSaved += answer => _help?.SaveCanned(answer);
            _window.CannedDeleted += id => _help?.DeleteCanned(id);
            _window.VisitRequested += (ticket, kind, critter, force) => _observe?.Request(ticket, kind, critter, force);
            _window.VisitAnswered += allow => _observe?.Answer(allow);
            _window.VisitsEnded += takeOutOnly => _observe?.EndVisits(takeOutOnly);
            _window.ReturnPressed += () => _observe?.Return();
            _window.ScanPressed += () => _observe?.Scan();
            _window.VisitCancelled += ticket => _observe?.Cancel(ticket);
        }

        // A notice that came while it was closed is shown once; an older one isn't left on a kept window.
        _window.ShowNotice(_lastNotice ?? string.Empty);
        _lastNotice = null;

        _window.OpenCentered();
        GameButton?.StyleClasses.Remove(MenuButton.StyleClassRedTopButton);
        _help.Refresh();
        Refresh();
    }

    /// <summary>Sets a client setting and writes it to disk, so it lasts past this session.</summary>
    private void SaveCVar(CVarDef<bool> cvar, bool value)
    {
        _cfg.SetCVar(cvar, value);
        _cfg.SaveToFile();
    }

    /// <summary>
    /// Sends a how-to question the player typed into the ahelp as their Mentor Help question, or adds it to the one
    /// they have open, and opens the window. One too long to send waits in the question box with the reason; one the
    /// server turns down is put back there. True when it was sent.
    /// </summary>
    public bool AskFromAHelp(string text)
    {
        Open();
        if (_help == null || _window == null)
            return false;

        var question = text.Trim();
        var clean = FormattedMessage.RemoveMarkupPermissive(question).Trim();
        if (clean.Length == 0)
            return false;

        if (clean.Length > MentorHelpLimits.MaxLength)
        {
            _window.SetQuestion(question);
            _window.ShowNotice(Loc.GetString("wg-mhelp-ahelp-too-long", ("max", MentorHelpLimits.MaxLength)));
            return false;
        }

        _fromAHelp = (question, clean, _help.Own?.Id, CountLine(_help.Own, clean));
        if (_help.Own is { Status: not MentorTicketStatus.Closed })
            _help.Post(null, question);
        else
            _help.Open(question, null, false);

        _window.ShowNotice(Loc.GetString("wg-mhelp-ahelp-moved"));
        return true;
    }

    private void ButtonPressed(BaseButton.ButtonEventArgs args)
    {
        Toggle();
    }

    private void Refresh()
    {
        // The question from the ahelp has arrived once the player's ticket holds one more line of it.
        if (_fromAHelp is { } sent && _help?.Own is { } own
            && CountLine(own, sent.Clean) > (own.Id == sent.Ticket ? sent.Count : 0))
            _fromAHelp = null;

        if (_window == null || _help == null)
            return;

        _window.SetState(new MentorHelpWindowState
        {
            Own = _help.Own,
            History = _help.History,
            Responder = _help.Responder,
            Staff = _help.Staff,
            IsMentor = _mentors?.IsMentor ?? false,
            OnDuty = _mentors?.OnDuty ?? false,
            StartOffDuty = _cfg.GetCVar(MentorCVars.StartOffDuty),
            ShowCrown = _cfg.GetCVar(MentorCVars.ShowCrown),
            MentorsOnDuty = _mentors?.OnDutyCount ?? 0,
            Tickets = _help.Tickets.Values,
            Canned = _help.Canned,
            CanEditCanned = _help.CanEditCanned,
            Sound = _cfg.GetCVar(MentorHelpCVars.Sound),
            ShowStaff = _cfg.GetCVar(MentorHelpCVars.ShowStaff),
            Tier = _mentors?.Tier ?? MentorTier.Trainee,
            VisitPrompt = _observe?.Prompt,
            Visits = _observe?.State ?? new WGMentorVisitStateEvent(),
            Critters = Critters(),
            ReturnKey = _observe?.ReturnKey(),
            ClockOffset = _help.ClockOffset,
            ApplicationStaff = _admin.HasFlag(AdminFlags.Adminhelp) || _admin.HasFlag(AdminFlags.Moderator),
        });
    }

    /// <summary>A reply in the player's own ticket: always a sound, and the button marked if the window is closed.</summary>
    private void OnOwnReply()
    {
        PlaySound();
        OnAlert();
        ChatOwnLine();
    }

    /// <summary>A new question or message in the queue: a sound if the responder wants one.</summary>
    private void OnQueueAlert(MentorHelpTicketView ticket)
    {
        if (_cfg.GetCVar(MentorHelpCVars.Sound))
            PlaySound();

        OnAlert();
        ChatQueueLine(ticket);
    }

    private void PlaySound()
    {
        _audio?.PlayGlobal(AlertSound, Filter.Local(), false);
    }

    private void OnAlert()
    {
        if (_window != null)
            return;

        if (GameButton is { } button && !button.StyleClasses.Contains(MenuButton.StyleClassRedTopButton))
            button.StyleClasses.Add(MenuButton.StyleClassRedTopButton);
    }

    /// <summary>
    /// A notice from the server shows in the open window. With it closed it waits for the window and marks the button,
    /// unless it turns down the question just sent from the ahelp: that opens the window with the question back in it.
    /// </summary>
    private void OnNotice(string text)
    {
        if (_window != null)
        {
            _window.ShowNotice(text);
        }
        else
        {
            _lastNotice = text;
            if (_fromAHelp != null)
                Open();
            else
                OnAlert();
        }

        // A refusal of the question sent from the ahelp: it goes back in the box to edit and send again.
        if (_fromAHelp is { } refused)
        {
            _window?.SetQuestion(refused.Text);
            _fromAHelp = null;
        }
    }

    /// <summary>Staff moved the player's ahelp here: the window opens on it.</summary>
    private void OnHandOff(string text)
    {
        _lastNotice = text;
        if (_window != null)
            _window.ShowNotice(text);
        else
            Open();
    }

    /// <summary>How many of the player's own lines in a ticket read exactly this.</summary>
    private static int CountLine(MentorHelpPlayerTicket? ticket, string text)
    {
        return ticket?.Lines.Count(l => l.Own && l.Text == text) ?? 0;
    }
}
