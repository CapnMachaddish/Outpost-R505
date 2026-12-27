using System.Linq;
using Content.Shared._WG.AHelpTickets;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Client._WG.AHelpTickets;

/// <summary>Keeps the round's tickets for the staff panel and the player's own ticket status, and sends staff actions.</summary>
public sealed partial class AHelpTicketClientSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    private readonly Dictionary<int, AHelpTicketInfo> _tickets = new();
    private readonly Dictionary<NetUserId, AHelpTicketPlayerCardMessage> _cards = new();

    /// <summary>The ticket last reported as viewed.</summary>
    private int? _viewing;

    /// <summary>This round's tickets, by key.</summary>
    public IReadOnlyDictionary<int, AHelpTicketInfo> Tickets => _tickets;

    /// <summary>The local player's own ticket, as the player sees it.</summary>
    public AHelpTicketPlayerStatusMessage? OwnStatus { get; private set; }

    /// <summary>The list changed; the ticket is null when the whole list was replaced.</summary>
    public event Action<AHelpTicketInfo?>? TicketsChanged;

    public event Action<AHelpTicketPlayerCardMessage>? CardReceived;
    public event Action<AHelpTicketTranscriptMessage>? TranscriptReceived;
    public event Action<AHelpTicketSearchResultsMessage>? SearchResultsReceived;
    public event Action<AHelpTicketPlayerStatusMessage>? OwnStatusChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<AHelpTicketListMessage>(OnList);
        SubscribeNetworkEvent<AHelpTicketUpdatedMessage>(OnUpdated);
        SubscribeNetworkEvent<AHelpTicketPlayerCardMessage>(OnCard);
        SubscribeNetworkEvent<AHelpTicketTranscriptMessage>(msg => TranscriptReceived?.Invoke(msg));
        SubscribeNetworkEvent<AHelpTicketSearchResultsMessage>(msg => SearchResultsReceived?.Invoke(msg));
        SubscribeNetworkEvent<AHelpTicketPlayerStatusMessage>(OnOwnStatus);
        SubscribeNetworkEvent<AHelpTicketAssistAlertMessage>(OnAssistAlert);
    }

    /// <summary>The newest ticket of a player this round.</summary>
    public AHelpTicketInfo? LatestFor(NetUserId player)
    {
        AHelpTicketInfo? latest = null;
        foreach (var ticket in _tickets.Values)
        {
            if (ticket.Player == player && (latest == null || ticket.Key > latest.Key))
                latest = ticket;
        }

        return latest;
    }

    /// <summary>The player's open ticket this round, whatever its age (an older one may have been reopened).</summary>
    public AHelpTicketInfo? OpenFor(NetUserId player)
    {
        AHelpTicketInfo? open = null;
        foreach (var ticket in _tickets.Values)
        {
            if (ticket.Player == player && !ticket.State.IsClosed() && (open == null || ticket.Key > open.Key))
                open = ticket;
        }

        return open;
    }

    /// <summary>The player card last received, if any.</summary>
    public AHelpTicketPlayerCardMessage? Card(NetUserId player)
    {
        return _cards.GetValueOrDefault(player);
    }

    public void Act(int key, AHelpTicketAction action)
    {
        RaiseNetworkEvent(new AHelpTicketActionMessage(key, action));
    }

    public void MacroUsed(int key, string macro)
    {
        RaiseNetworkEvent(new AHelpTicketMacroUsedMessage(key, macro));
    }

    /// <summary>
    /// Sends a macro's reply. The server sends it on the staffer's behalf and applies the macro to the ticket the
    /// reply lands on, whether it opens one or joins one, so nothing here has to guess which ticket that is.
    /// </summary>
    public void SendMacroReply(NetUserId player, string text, bool playSound, bool adminOnly, string macro, AHelpTicketAction? action)
    {
        RaiseNetworkEvent(new AHelpTicketMacroReplyMessage(player, text, playSound, adminOnly, macro, action));
    }

    public void RequestCard(NetUserId player)
    {
        RaiseNetworkEvent(new AHelpTicketPlayerCardRequest(player));
    }

    /// <summary>Tells the server which ticket this staffer has open, so others see who is looking at it.</summary>
    public void View(int? key)
    {
        if (key == _viewing)
            return;

        _viewing = key;
        RaiseNetworkEvent(new AHelpTicketViewMessage(key));
    }

    /// <summary>Asks the other staff online to look at a ticket.</summary>
    public void Assist(int key)
    {
        RaiseNetworkEvent(new AHelpTicketAssistMessage(key));
    }

    /// <summary>Moves the player out of whatever they are stuck in, as their own Unstick me does.</summary>
    public void Unstick(NetUserId player)
    {
        RaiseNetworkEvent(new AHelpTicketUnstickMessage(player));
    }

    /// <summary>Puts the player's own ID back in its PDA and in their hands, or prints a new pair.</summary>
    public void ProvideId(NetUserId player)
    {
        RaiseNetworkEvent(new AHelpTicketProvideIdMessage(player));
    }

    /// <summary>Puts the staffer aboard a ship, as Shipmaster's jump does.</summary>
    public void JumpToShip(NetEntity grid)
    {
        RaiseNetworkEvent(new AHelpTicketShipJumpMessage(grid));
    }

    /// <summary>Posts a guidebook page in the player's ticket as a link they can open.</summary>
    public void ShareGuide(NetUserId player, string guide)
    {
        RaiseNetworkEvent(new AHelpTicketGuideMessage(player, guide));
    }

    /// <summary>Posts a setting in the player's ticket as a link that opens the options window on it.</summary>
    public void ShareSetting(NetUserId player, string setting)
    {
        RaiseNetworkEvent(new AHelpTicketSettingMessage(player, setting));
    }

    /// <summary>Asks for this round's ahelp lines again, for a ticket panel built after they were sent.</summary>
    public void RequestHistory()
    {
        RaiseNetworkEvent(new AHelpTicketHistoryRequest());
    }

    /// <summary>The local player has had the last staff reply on screen.</summary>
    public void SendSeen()
    {
        RaiseNetworkEvent(new AHelpTicketSeenMessage());
    }

    /// <summary>The local player closes their own open ticket.</summary>
    public void CloseOwnTicket()
    {
        if (OwnStatus is { } status)
            RaiseNetworkEvent(new AHelpTicketPlayerCloseMessage(status.Key));
    }

    /// <summary>Gives the player their job loadout again, free or paid from their bank.</summary>
    public void GiveLoadout(NetUserId player, bool charge, int price)
    {
        RaiseNetworkEvent(new AHelpTicketLoadoutMessage(player, charge, price));
    }

    public void RequestTranscript(int number)
    {
        RaiseNetworkEvent(new AHelpTicketTranscriptRequest(number));
    }

    public void Search(string text)
    {
        RaiseNetworkEvent(new AHelpTicketSearchRequest(text));
    }

    private void OnList(AHelpTicketListMessage msg)
    {
        // A fresh list follows a reconnect or round end, when the server has forgotten what this staffer was viewing,
        // or a permission change, when it may not have: clear a view the new list no longer holds.
        if (_viewing is { } viewing && msg.Tickets.All(t => t.Key != viewing))
            RaiseNetworkEvent(new AHelpTicketViewMessage(null));
        _viewing = null;
        _tickets.Clear();
        foreach (var ticket in msg.Tickets)
        {
            _tickets[ticket.Key] = ticket;
        }

        TicketsChanged?.Invoke(null);
    }

    private void OnUpdated(AHelpTicketUpdatedMessage msg)
    {
        _tickets[msg.Ticket.Key] = msg.Ticket;
        TicketsChanged?.Invoke(msg.Ticket);
    }

    private void OnCard(AHelpTicketPlayerCardMessage msg)
    {
        _cards[msg.Player] = msg;
        CardReceived?.Invoke(msg);
    }

    /// <summary>Another staffer asked for help with a ticket: its own sound, whether or not admin chat is shown.</summary>
    private void OnAssistAlert(AHelpTicketAssistAlertMessage msg)
    {
        _audio.PlayGlobal(new SoundPathSpecifier(msg.Sound), Filter.Local(), false);
    }

    private void OnOwnStatus(AHelpTicketPlayerStatusMessage msg)
    {
        OwnStatus = msg;
        OwnStatusChanged?.Invoke(msg);
    }
}
