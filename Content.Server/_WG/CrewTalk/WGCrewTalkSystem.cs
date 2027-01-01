using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Logs;
using Content.Shared._WG.CrewTalk;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.CrewTalk;

/// <summary>
/// Carries short private exchanges between a crew's host and players who could join it. Only the player asking can start
/// one, both have to be able to take part in the round, and every line is in the admin log.
/// </summary>
public sealed partial class WGCrewTalkSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;

    private readonly Dictionary<(int Crew, NetUserId Guest), WGCrewTalk> _talks = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextMessage = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGCrewTalkSendEvent>(OnSend);
        SubscribeNetworkEvent<WGCrewTalkStopEvent>(OnStop);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _talks.Clear();
            _nextMessage.Clear();
        });
    }

    private void OnSend(WGCrewTalkSendEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.Status != SessionStatus.InGame)
            return;

        var refusal = WGCrewTalkRefusal.TooFast;
        if (!_nextMessage.TryGetValue(session.UserId, out var next) || next <= _timing.RealTime)
        {
            _nextMessage[session.UserId] = _timing.RealTime + WGCrewTalk.Cooldown;
            refusal = Send(session, msg.Crew, msg.Guest, msg.Text);
        }

        if (refusal == WGCrewTalkRefusal.None)
            return;

        // Crafted network data can deliver null, or far more text than the box takes.
        var text = msg.Text ?? string.Empty;
        if (text.Length > WGRoundSetupPolicy.MaximumPostingLength)
            text = text[..WGRoundSetupPolicy.MaximumPostingLength];
        RaiseNetworkEvent(new WGCrewTalkRefusedEvent(msg.Crew, msg.Guest, refusal, text), session);
    }

    /// <summary>Delivers a message to a crew's host, or a host's answer to <paramref name="guestId"/>; says why if it can't.</summary>
    public WGCrewTalkRefusal Send(ICommonSession sender, int crew, NetUserId? guestId, string? input)
    {
        if (!WGRoundSetupPolicy.TryNormalizePosting(input, out var text))
            return WGCrewTalkRefusal.Text;
        if (!_crews.TryGetTalkHost(crew, out var host, out var crewName))
            return WGCrewTalkRefusal.NoHost;

        WGCrewTalk? talk;
        WGCrewTalkRefusal refusal;
        ICommonSession? guest;
        if (guestId is { } answered)
        {
            // A host answers players who wrote to them, and can't write to anyone first.
            if (sender != host || !_talks.TryGetValue((crew, answered), out talk))
                return WGCrewTalkRefusal.CantAsk;
            if (!_players.TryGetSessionById(answered, out guest) || !_crews.CanAskCrew(crew, guest))
                return WGCrewTalkRefusal.GuestGone;
            talk.SetHost(host.UserId);
            refusal = talk.Answer();
        }
        else
        {
            guest = sender;
            if (!_crews.CanAskCrew(crew, guest))
                return WGCrewTalkRefusal.CantAsk;
            if (!_talks.TryGetValue((crew, guest.UserId), out talk))
                talk = new WGCrewTalk();
            talk.SetHost(host.UserId);
            refusal = talk.Ask(Waiting(guest.UserId));
            if (refusal == WGCrewTalkRefusal.None)
                _talks[(crew, guest.UserId)] = talk;
        }

        if (refusal != WGCrewTalkRefusal.None)
            return refusal;

        var receiver = guestId == null ? host : guest;
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"Crew message from {sender:player} to {receiver:player} about crew {crewName} ({crew}): {text}");

        var guestName = _crews.TalkName(guest.UserId);
        var hostName = _crews.TalkName(host.UserId);
        RaiseNetworkEvent(new WGCrewTalkLineEvent(crew, guest.UserId, crewName, guestName, sender == host, text), host);
        RaiseNetworkEvent(new WGCrewTalkLineEvent(crew, null, crewName, hostName, sender == guest, text), guest);
        return WGCrewTalkRefusal.None;
    }

    /// <summary>
    /// How many crews a player waits on an answer from. A host who is asleep or away still has the questions, so theirs count.
    /// </summary>
    public int Waiting(NetUserId guest) => _talks.Count(entry =>
        entry.Key.Guest == guest && _crews.CrewHost(entry.Key.Crew) is { } host && entry.Value.WaitsOn(host));

    private void OnStop(WGCrewTalkStopEvent msg, EntitySessionEventArgs args)
    {
        if (!_crews.IsCrewHost(msg.Crew, args.SenderSession.UserId) || !_talks.TryGetValue((msg.Crew, msg.Guest), out var talk) || talk.Stopped)
            return;

        talk.Stop();
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"{args.SenderSession:player} stopped crew messages from {msg.Guest} about crew {msg.Crew}");
    }
}
