using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.Shared._WG.AHelpTickets;
using Content.Shared.Administration;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;

namespace Content.Client._WG.AHelpTickets;

/// <summary>The staff side of ahelp when tickets are on: the ticket panel in a window or popped out, with one chat panel per player.</summary>
public sealed partial class WGTicketAHelpUIHandler : IAHelpUIHandler
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly NetUserId _owner;
    private readonly Dictionary<NetUserId, WGAHelpChatPanel> _panels = new();

    /// <summary>Every line shown, so one sent again isn't shown twice.</summary>
    private readonly HashSet<(NetUserId Channel, NetUserId Sender, DateTime SentAt, string Text)> _received = new();

    private DefaultWindow? _window;
    private IClydeWindow? _clydeWindow;
    private WindowRoot? _windowRoot;
    private AHelpTicketHistoryWindow? _history;
    private bool _everOpened;

    /// <summary>A ticket number clicked in chat that isn't in this round, waiting for the server to look it up.</summary>
    private int? _pendingNumber;

    /// <summary>The ticket system this handler listens to, so it stops listening to the same one.</summary>
    private AHelpTicketClientSystem? _ticketSystem;

    public AHelpTicketsControl? Control { get; private set; }

    public WGTicketAHelpUIHandler(NetUserId owner)
    {
        IoCManager.InjectDependencies(this);
        _owner = owner;

        // The round's lines may have come before the client knew it was staff, into a window since thrown away.
        if (_entities.TrySystem<AHelpTicketClientSystem>(out var tickets))
        {
            tickets.RequestHistory();
            tickets.TranscriptReceived += OnTranscript;
            _ticketSystem = tickets;
        }
    }

    public bool IsAdmin => true;
    public bool IsOpen => _window is { Disposed: false, IsOpen: true } || _clydeWindow is { IsDisposed: false };

    public event Action? OnClose;
    public event Action? OnOpen;
    public Action<NetUserId, string, bool, bool>? SendMessageAction { get; set; }
    public event Action<NetUserId, string>? InputTextChanged;

    public void Receive(SharedBwoinkSystem.BwoinkTextMessage message)
    {
        // The history can come twice, pushed on connect and asked for by this panel.
        if (!_received.Add((message.UserId, message.TrueSender, message.SentAt, message.Text)))
            return;

        EnsurePanel(message.UserId).ReceiveLine(message);
        Control?.OnLine(message.UserId);
    }

    public void Open(NetUserId channel, bool relayActive)
    {
        EnsureControl();
        if (channel != _owner)
            Control!.OpenPlayer(channel);

        OpenWindow();
    }

    /// <summary>Opens the panel on a ticket of this round by its key, as a chat link asks.</summary>
    public void OpenTicket(int key)
    {
        EnsureControl();
        Control!.OpenTicket(key);
        OpenWindow();
    }

    /// <summary>
    /// Opens a ticket by the number staff see, as a <c>#12</c> in admin chat asks: this round's in the panel, closed
    /// ones included, and an earlier round's in Ticket history once the server has found it.
    /// </summary>
    public void OpenTicketNumber(int number)
    {
        if (!_entities.TrySystem<AHelpTicketClientSystem>(out var tickets))
            return;

        foreach (var ticket in tickets.Tickets.Values)
        {
            if (ticket.Number != number)
                continue;

            _pendingNumber = null;
            EnsureControl();
            Control!.OpenTicket(ticket.Key, showClosed: true);
            OpenWindow();
            return;
        }

        _pendingNumber = number;
        tickets.RequestTranscript(number);
    }

    private void OnTranscript(AHelpTicketTranscriptMessage msg)
    {
        if (msg.Number != _pendingNumber)
            return;

        _pendingNumber = null;
        if (msg.Ticket == null)
        {
            _entities.System<SharedPopupSystem>().PopupCursor(Loc.GetString("wg-ahelp-ticket-link-missing", ("number", msg.Number)));
            return;
        }

        OpenHistory().ShowTicket(msg);
    }

    public void ToggleWindow()
    {
        if (IsOpen)
            Close();
        else
        {
            EnsureControl();
            OpenWindow();
        }
    }

    public void Close()
    {
        _window?.Close();

        if (_clydeWindow == null)
            return;

        // A popped-out panel can't go back into the window, so it is rebuilt next time; the chats are kept.
        _clydeWindow.RequestClosed -= OnRequestClosed;
        _clydeWindow.Dispose();
        _clydeWindow = null;
        _windowRoot = null;
        foreach (var panel in _panels.Values)
        {
            panel.Orphan();
        }

        Control?.Dispose();
        Control = null;
        OnClose?.Invoke();
    }

    public void DiscordRelayChanged(bool active)
    {
    }

    public void PeopleTypingUpdated(BwoinkPlayerTypingUpdated args)
    {
        if (_panels.TryGetValue(args.Channel, out var panel))
            panel.UpdatePlayerTyping(args.PlayerName, args.Typing);

        Control?.PeopleTypingUpdated(args);
    }

    /// <summary>Sends a staff line in a player's ahelp, as typed in their chat panel.</summary>
    public void Send(NetUserId channel, string text, bool playSound, bool adminOnly)
    {
        SendMessageAction?.Invoke(channel, text, playSound, adminOnly);
    }

    public bool TryGetChannel(NetUserId channel, [NotNullWhen(true)] out WGAHelpChatPanel? panel)
    {
        return _panels.TryGetValue(channel, out panel);
    }

    /// <summary>Shows only this player's chat panel.</summary>
    public void ShowPanel(NetUserId channel)
    {
        var shown = EnsurePanel(channel);
        foreach (var panel in _panels.Values)
        {
            panel.Visible = panel == shown;
        }
    }

    /// <summary>The ticket history window, opened if need be.</summary>
    public AHelpTicketHistoryWindow OpenHistory()
    {
        if (_history is not { Disposed: false })
            _history = new AHelpTicketHistoryWindow();

        if (!_history.IsOpen)
            _history.OpenCentered();

        _history.MoveToFront();
        return _history;
    }

    /// <summary>Moves the panel into an OS window of its own.</summary>
    public void PopOut()
    {
        if (_window == null || Control == null)
            return;

        Control.Orphan();
        _window.Dispose();
        _window = null;
        _everOpened = false;

        _clydeWindow = _clyde.CreateWindow(new WindowCreateParameters
        {
            Maximized = false,
            Title = Loc.GetString("wg-ahelp-tickets-title"),
            Monitor = _clyde.EnumerateMonitors().First(),
            Width = 1280,
            Height = 680,
        });
        _clydeWindow.RequestClosed += OnRequestClosed;
        _clydeWindow.DisposeOnClose = true;
        _windowRoot = _ui.CreateWindowRoot(_clydeWindow);
        _windowRoot.AddChild(Control);
    }

    private void OnRequestClosed(WindowRequestClosedEventArgs args)
    {
        Close();
    }

    private void OpenWindow()
    {
        if (_window == null)
            return;

        if (_everOpened)
            _window.Open();
        else
            _window.OpenCentered();
    }

    private void EnsureControl()
    {
        if (Control is { Disposed: false })
            return;

        Control = new AHelpTicketsControl(this) { VerticalExpand = true, HorizontalExpand = true };
        foreach (var panel in _panels.Values)
        {
            panel.Orphan();
            panel.Visible = false;
            Control.BwoinkArea.AddChild(panel);
        }

        _window = new DefaultWindow
        {
            Title = Loc.GetString("wg-ahelp-tickets-title"),
            // The three columns side by side need about 1070; narrower, the last one slides over the chat's.
            MinSize = new Vector2(1120, 560),
            SetSize = new Vector2(1280, 680),
        };
        _window.Contents.AddChild(Control);
        _window.OnClose += () =>
        {
            Control?.Hidden();
            OnClose?.Invoke();
        };
        _window.OnOpen += () =>
        {
            Control?.Shown();
            OnOpen?.Invoke();
            _everOpened = true;
        };
    }

    private WGAHelpChatPanel EnsurePanel(NetUserId channel)
    {
        EnsureControl();
        if (_panels.TryGetValue(channel, out var panel))
            return panel;

        panel = new WGAHelpChatPanel(channel, _owner, false, text => SendMessageAction?.Invoke(channel, text,
            (Control?.PlaySound.Pressed ?? true) && !(Control?.AdminOnly.Pressed ?? false),
            Control?.AdminOnly.Pressed ?? false))
        {
            Visible = false,
        };
        panel.InputTextChanged += text => InputTextChanged?.Invoke(channel, text);
        _panels[channel] = panel;
        Control!.BwoinkArea.AddChild(panel);
        return panel;
    }

    public void Dispose()
    {
        if (_ticketSystem != null)
            _ticketSystem.TranscriptReceived -= OnTranscript;
        _ticketSystem = null;

        _history?.Dispose();
        _clydeWindow?.Dispose();
        _window?.Dispose();
        Control?.Dispose();
        _window = null;
        _clydeWindow = null;
        Control = null;
        _panels.Clear();
        _received.Clear();
    }
}
