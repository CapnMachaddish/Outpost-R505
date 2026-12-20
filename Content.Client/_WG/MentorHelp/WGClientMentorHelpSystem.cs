using System.Linq;
using Content.Shared._WG.MentorHelp;
using Robust.Shared.Network;

namespace Content.Client._WG.MentorHelp;

/// <summary>What the server tells this client about Mentor Help: its own ticket and, as a responder, the queue.</summary>
public sealed class WGClientMentorHelpSystem : EntitySystem
{
    /// <summary>This player's latest ticket, or null.</summary>
    public MentorHelpPlayerTicket? Own { get; private set; }

    /// <summary>This player's other questions this round, all closed, newest first.</summary>
    public IReadOnlyList<MentorHelpPlayerTicket> History { get; private set; } = new List<MentorHelpPlayerTicket>();

    /// <summary>Whether this player answers tickets (on-duty mentor or staff).</summary>
    public bool Responder { get; private set; }

    /// <summary>Whether this player sees tickets as staff.</summary>
    public bool Staff { get; private set; }

    /// <summary>The tickets this player may see as a responder, by id.</summary>
    public IReadOnlyDictionary<int, MentorHelpTicketView> Tickets => _tickets;

    /// <summary>Raised when anything here changes.</summary>
    public event Action? Changed;

    /// <summary>Raised when a responder wrote in this player's own ticket.</summary>
    public event Action? OwnReply;

    /// <summary>Raised with a ticket this responder sees when it is new or has a new message.</summary>
    public event Action<MentorHelpTicketView>? QueueAlert;

    /// <summary>Raised with a notice from the server.</summary>
    public event Action<string>? Notice;

    /// <summary>Raised with a notice that opens the window: staff moved this player's ahelp to Mentor Help.</summary>
    public event Action<string>? HandOff;

    /// <summary>The canned answers, for responders.</summary>
    public IReadOnlyList<MentorCannedAnswer> Canned { get; private set; } = new List<MentorCannedAnswer>();

    /// <summary>Whether this player may edit the canned answers.</summary>
    public bool CanEditCanned { get; private set; }

    /// <summary>How far the server's clock is ahead of this PC's, from the last state it sent.</summary>
    public TimeSpan ClockOffset { get; private set; }

    /// <summary>The server's time now, for comparing with the times it sends (opened, reopen until).</summary>
    public DateTime ServerNow => DateTime.UtcNow + ClockOffset;

    private readonly Dictionary<int, MentorHelpTicketView> _tickets = new();

    private void MeasureClock(DateTime serverNow)
    {
        if (serverNow != default)
            ClockOffset = serverNow - DateTime.UtcNow;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorHelpPlayerStateEvent>(OnPlayerState);
        SubscribeNetworkEvent<WGMentorHelpSnapshotEvent>(OnSnapshot);
        SubscribeNetworkEvent<WGMentorHelpTicketEvent>(OnTicket);
        SubscribeNetworkEvent<WGMentorHelpTicketLineEvent>(OnTicketLine);
        SubscribeNetworkEvent<WGMentorHelpTypingEvent>(OnTyping);
        SubscribeNetworkEvent<WGMentorHelpTicketRemovedEvent>(OnRemoved);
        SubscribeNetworkEvent<WGMentorHelpNoticeEvent>(OnNotice);
        SubscribeNetworkEvent<WGMentorCannedListEvent>(OnCanned);
    }

    /// <summary>Tells the server this player started or stopped typing in a ticket; null for their own.</summary>
    public void SetTyping(int? ticket, bool typing)
    {
        RaiseNetworkEvent(new WGMentorHelpTypingRequest { TicketId = ticket, Typing = typing });
    }

    public void SaveCanned(MentorCannedAnswer answer)
    {
        RaiseNetworkEvent(new WGMentorCannedSaveRequest { Answer = answer });
    }

    public void DeleteCanned(int id)
    {
        RaiseNetworkEvent(new WGMentorCannedDeleteRequest { Id = id });
    }

    private void OnCanned(WGMentorCannedListEvent ev)
    {
        Canned = ev.Answers;
        CanEditCanned = ev.CanEdit;
        Changed?.Invoke();
    }

    public void Open(string text, string? topic, bool secret)
    {
        RaiseNetworkEvent(new WGMentorHelpOpenRequest { Text = text, Topic = topic, Secret = secret });
    }

    /// <summary>Posts in a ticket; null for this player's own.</summary>
    public void Post(int? ticket, string text)
    {
        RaiseNetworkEvent(new WGMentorHelpPostRequest { TicketId = ticket, Text = text });
    }

    public void Act(int ticket, MentorHelpAction action, string? note = null, string? target = null)
    {
        RaiseNetworkEvent(new WGMentorHelpActionRequest { TicketId = ticket, Action = action, Note = note, Target = target });
    }

    public void PlayerAct(MentorHelpPlayerAction action, bool up = false, string? comment = null)
    {
        RaiseNetworkEvent(new WGMentorHelpPlayerActionRequest { Action = action, Up = up, Comment = comment });
    }

    public void Refresh()
    {
        RaiseNetworkEvent(new WGMentorHelpRefreshRequest());
    }

    /// <summary>Staff: moves a player's ahelp to Mentor Help.</summary>
    public void SendFromAHelp(NetUserId player)
    {
        RaiseNetworkEvent(new WGMentorHelpFromAHelpRequest { Player = player });
    }

    private void OnPlayerState(WGMentorHelpPlayerStateEvent ev)
    {
        MeasureClock(ev.ServerNow);
        var before = Own?.Id == ev.Ticket?.Id ? Own?.Lines.Count(l => !l.Own) ?? 0 : 0;
        var after = ev.Ticket?.Lines.Count(l => !l.Own) ?? 0;
        Own = ev.Ticket;
        if (ev.History != null)
            History = ev.History;

        if (after > before)
            OwnReply?.Invoke();

        Changed?.Invoke();
    }

    private void OnSnapshot(WGMentorHelpSnapshotEvent ev)
    {
        MeasureClock(ev.ServerNow);
        Responder = ev.Responder;
        Staff = ev.Staff;
        _tickets.Clear();
        foreach (var ticket in ev.Tickets)
        {
            _tickets[ticket.Id] = ticket;
        }

        Changed?.Invoke();
    }

    private void OnTicket(WGMentorHelpTicketEvent ev)
    {
        MeasureClock(ev.ServerNow);
        _tickets[ev.Ticket.Id] = ev.Ticket;
        // A responder's own question already sounds through OwnReply.
        if (ev.Alert && !ev.Ticket.Mine && ev.Ticket.Lines.LastOrDefault() is { Own: false })
            QueueAlert?.Invoke(ev.Ticket);

        Changed?.Invoke();
    }

    /// <summary>One new line in a ticket this client has: the server sends the line alone and the rest of the ticket.</summary>
    private void OnTicketLine(WGMentorHelpTicketLineEvent ev)
    {
        if (_tickets.TryGetValue(ev.Ticket.Id, out var had))
            ev.Ticket.Lines = had.Lines;
        else
            Refresh(); // Out of step with the server: the rest of the conversation comes with the state.

        ev.Ticket.Lines.Add(ev.Line);
        _tickets[ev.Ticket.Id] = ev.Ticket;
        // A responder's own question already sounds through OwnReply.
        if (ev.Alert && !ev.Ticket.Mine && !ev.Line.Own)
            QueueAlert?.Invoke(ev.Ticket);

        Changed?.Invoke();
    }

    private void OnTyping(WGMentorHelpTypingEvent ev)
    {
        if (ev.Own)
        {
            if (Own is not { } own || own.Id != ev.Id || own.ResponderTyping == ev.ResponderTyping)
                return;

            own.ResponderTyping = ev.ResponderTyping;
        }
        else if (_tickets.TryGetValue(ev.Id, out var ticket))
        {
            ticket.Typing = ev.Typing;
        }
        else
        {
            return;
        }

        Changed?.Invoke();
    }

    private void OnRemoved(WGMentorHelpTicketRemovedEvent ev)
    {
        if (_tickets.Remove(ev.Id))
            Changed?.Invoke();
    }

    private void OnNotice(WGMentorHelpNoticeEvent ev)
    {
        if (ev.Open)
            HandOff?.Invoke(ev.Text);
        else
            Notice?.Invoke(ev.Text);
    }
}
