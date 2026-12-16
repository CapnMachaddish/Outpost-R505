using Content.Server._NF.Radio;
using Content.Server.Administration.Logs;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.QuickSignals;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Hands.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stealth.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.QuickSignals;

/// <summary>
/// Sends a quick signal from a player's shortband radio to every player whose radio would hear shortband from there.
/// Nothing is said on the channel: each listener's client shows a notice.
/// </summary>
public sealed partial class WGQuickSignalSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Shortband, the channel signals ride on.</summary>
    public const string Channel = "Traffic";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>When each sender's signals of the last minute went out.</summary>
    private readonly Dictionary<EntityUid, List<TimeSpan>> _sent = new();

    /// <summary>The <see cref="WGQuickSignalEvent.Source"/> of each body under each name it has signalled by.</summary>
    private readonly Dictionary<(EntityUid, string), int> _sources = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGQuickSignalSendEvent>(OnSend);
        SubscribeNetworkEvent<WGQuickSignalCrewRequestEvent>(OnCrewRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _sent.Clear();
        _sources.Clear();
    }

    private void OnSend(WGQuickSignalSendEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } sender)
            return;

        var result = TrySend(sender, msg.Signal, out _, msg.CrewOnly);
        if (FailureText(result) is { } text)
            _popup.PopupEntity(Loc.GetString(text), sender, sender);
    }

    private static string? FailureText(WGQuickSignalResult result)
    {
        return result switch
        {
            WGQuickSignalResult.Disabled => "wg-quick-signal-fail-disabled",
            WGQuickSignalResult.Incapacitated => "wg-quick-signal-fail-incapacitated",
            WGQuickSignalResult.Cuffed => "wg-quick-signal-fail-cuffed",
            WGQuickSignalResult.NoHands => "wg-quick-signal-fail-no-hands",
            WGQuickSignalResult.NoRadio => "wg-quick-signal-fail-no-radio",
            WGQuickSignalResult.NoCrew => "wg-quick-signal-fail-no-crew",
            WGQuickSignalResult.TooSoon => "wg-quick-signal-fail-too-soon",
            WGQuickSignalResult.NoSignal => "wg-quick-signal-fail-no-signal",
            _ => null,
        };
    }

    /// <summary>
    /// Sends a signal from this body's shortband radio. <paramref name="listeners"/> are the bodies whose radios
    /// picked it up, the sender left out; those <see cref="Reached"/> picks with a player are sent the notice.
    /// </summary>
    public WGQuickSignalResult TrySend(EntityUid sender, ProtoId<WGQuickSignalPrototype> id, out List<EntityUid> listeners, bool crewOnly = false)
    {
        listeners = new List<EntityUid>();

        if (!_prototype.TryIndex(id, out var signal))
            return WGQuickSignalResult.Unknown;

        if (!_cfg.GetCVar(WGQuickSignalCVars.Enabled))
            return WGQuickSignalResult.Disabled;

        // Critical is Wolfmed's unconscious stage.
        if (_mobState.IsIncapacitated(sender) || HasComp<SleepingComponent>(sender))
            return WGQuickSignalResult.Incapacitated;

        if (TryComp<CuffableComponent>(sender, out var cuffs) && cuffs.CuffedHandCount > 0)
            return WGQuickSignalResult.Cuffed;

        // A downed body needs a hand to work its radio. A severed or disabled hand is gone from HandsComponent.
        if (HasComp<WolfmedDownedComponent>(sender) && !(TryComp<HandsComponent>(sender, out var hands) && hands.Count > 0))
            return WGQuickSignalResult.NoHands;

        if (!TryGetRadio(sender, out var radio))
            return WGQuickSignalResult.NoRadio;

        if (crewOnly && !InCrew(sender))
            return WGQuickSignalResult.NoCrew;

        if (!Allowed(sender))
            return WGQuickSignalResult.TooSoon;

        // A signal that a jammer, an EMP or a comms blackout eats still counts against the limit.
        _sent[sender].Add(_timing.CurTime);

        var channel = _prototype.Index<RadioChannelPrototype>(Channel);
        var frequency = _radio.GetFrequency(sender, channel);
        var attempt = new RadioSendAttemptEvent(channel, radio, frequency);
        RaiseLocalEvent(ref attempt);
        RaiseLocalEvent(radio, ref attempt);
        if (attempt.Cancelled)
            return WGQuickSignalResult.NoSignal;

        var notice = Describe(sender, radio, signal);
        notice.CrewOnly = crewOnly;
        FindListeners(sender, radio, channel, frequency, listeners);

        // NPCs, and players who take no signals, don't use up the places a crowd leaves.
        var players = new List<EntityUid>();
        foreach (var listener in listeners)
        {
            if (TryComp<ActorComponent>(listener, out var actor) &&
                _netCfg.GetClientCVar(actor.PlayerSession.Channel, WGQuickSignalCVars.Receive))
                players.Add(listener);
        }

        var reached = Reached(sender, signal, players, crewOnly);
        foreach (var (body, crew) in reached)
        {
            Notify(body, sender, notice, crew: crew);
        }

        Notify(sender, sender, notice, own: true);

        var kind = crewOnly ? "crew-only" : "open";
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"Quick signal {signal.ID} ({kind}) from {ToPrettyString(sender):user} as {notice.Sender} on shortband, sent to {reached.Count} of {players.Count} players");
        return WGQuickSignalResult.Sent;
    }

    /// <summary>How near a recipient must be to be told whose head to put the icon over: about a screen away.</summary>
    public const float HeadRange = 25f;

    /// <summary>
    /// Whether a recipient is told whose body sent a signal, for its icon over their head: the sender always, others
    /// within <see cref="HeadRange"/> unless the sender is cloaked, as the icon would give them away.
    /// </summary>
    public bool ShowsHead(EntityUid recipient, EntityUid sender, bool own)
    {
        if (own)
            return true;

        if (TryComp<StealthComponent>(sender, out var stealth) && stealth.Enabled)
            return false;

        return _transform.GetMapCoordinates(recipient).InRange(_transform.GetMapCoordinates(sender), HeadRange);
    }

    /// <summary>Sends a body's player their own copy of a notice.</summary>
    private void Notify(EntityUid body, EntityUid sender, WGQuickSignalEvent notice, bool own = false, bool crew = false)
    {
        if (!TryComp<ActorComponent>(body, out var actor))
            return;

        RaiseNetworkEvent(new WGQuickSignalEvent
        {
            Signal = notice.Signal,
            Sender = notice.Sender,
            Source = notice.Source,
            Ship = notice.Ship,
            Located = notice.Located,
            Position = notice.Position,
            Map = notice.Map,
            CrewOnly = notice.CrewOnly,
            Body = ShowsHead(body, sender, own) ? GetNetEntity(sender) : null,
            Own = own,
            Crew = crew,
        }, actor.PlayerSession);
    }

    /// <summary>The radio this body would speak on shortband with: the headset it wears, or its own built-in radio.</summary>
    public bool TryGetRadio(EntityUid sender, out EntityUid radio)
    {
        if (TryComp<WearingHeadsetComponent>(sender, out var wearing) &&
            TryComp<EncryptionKeyHolderComponent>(wearing.Headset, out var keys) &&
            keys.Channels.Contains(Channel))
        {
            radio = wearing.Headset;
            return true;
        }

        if (TryComp<IntrinsicRadioTransmitterComponent>(sender, out var intrinsic) && intrinsic.Channels.Contains(Channel))
        {
            radio = sender;
            return true;
        }

        radio = default;
        return false;
    }

    /// <summary>
    /// What listeners are told: the name the radio would give the sender, the ship they are aboard, and for a
    /// locating signal where they are. A ship hiding its label, or a sender whose voice is disguised, names no ship.
    /// </summary>
    public WGQuickSignalEvent Describe(EntityUid sender, EntityUid radio, WGQuickSignalPrototype signal)
    {
        var real = Name(sender);
        var voice = new TransformSpeakerNameEvent(sender, real);
        RaiseLocalEvent(sender, voice);
        var disguised = voice.VoiceName != real;

        // The radio adds a rank to the name; asked again so a rank alone doesn't read as a disguise.
        var radioName = new TransformSpeakerNameEvent(sender, real) { FromRadio = true };
        RaiseLocalEvent(sender, radioName);

        // Some radios give a name of their own, such as a dead crewman's headset calling out.
        var channel = _prototype.Index<RadioChannelPrototype>(Channel);
        var transform = new RadioTransformMessageEvent(channel, radio, radioName.VoiceName, string.Empty, sender);
        RaiseLocalEvent(radio, ref transform);
        disguised |= transform.Name != radioName.VoiceName;

        if (!_sources.TryGetValue((sender, transform.Name), out var source))
            _sources[(sender, transform.Name)] = source = _sources.Count + 1;

        var notice = new WGQuickSignalEvent
        {
            Signal = signal.ID,
            Sender = transform.Name,
            Source = source,
            Ship = disguised ? null : ShipName(sender),
        };

        if (signal.Locate)
        {
            notice.Located = true;
            notice.Position = _transform.GetWorldPosition(sender);
            notice.Map = Transform(sender).MapUid is { } map ? GetNetEntity(map) : NetEntity.Invalid;
        }

        return notice;
    }

    private string? ShipName(EntityUid sender)
    {
        var xform = Transform(sender);
        if (xform.GridUid is not { } grid || grid == xform.MapUid)
            return null;

        if (TryComp<IFFComponent>(grid, out var iff) &&
            (iff.Flags & (IFFFlags.Hide | IFFFlags.HideLabel | IFFFlags.HideLabelAlways)) != 0)
            return null;

        var name = Name(grid);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    /// <summary>
    /// The bodies whose radios hear shortband from this radio, by the rules <see cref="RadioSystem.SendRadioMessage"/>
    /// applies: the channel, the frequency, the same map, the channel's range, and anything that refuses reception.
    /// </summary>
    private void FindListeners(EntityUid sender, EntityUid radio, RadioChannelPrototype channel, int frequency, List<EntityUid> found)
    {
        var source = _transform.GetMapCoordinates(radio);
        var query = EntityQueryEnumerator<ActiveRadioComponent, TransformComponent>();
        while (query.MoveNext(out var receiver, out var active, out var xform))
        {
            if (!active.ReceiveAllChannels && !active.Channels.Contains(channel.ID))
                continue;

            if (!TryGetListener(receiver, xform, out var listener) || listener == sender || found.Contains(listener))
                continue;

            if (!HasComp<GhostComponent>(receiver) && _radio.GetFrequency(receiver, channel) != frequency)
                continue;

            if (xform.MapID != source.MapId)
                continue;

            if (channel.MaxRange is { } range && range > 0 &&
                (_transform.GetWorldPosition(xform) - source.Position).Length() > range)
                continue;

            var attempt = new RadioReceiveAttemptEvent(channel, radio, receiver);
            RaiseLocalEvent(ref attempt);
            RaiseLocalEvent(receiver, ref attempt);
            if (!attempt.Cancelled)
                found.Add(listener);
        }
    }

    /// <summary>Who hears a radio: a headset's wearer, or a body with a radio of its own. Intercoms and handhelds have nobody.</summary>
    private bool TryGetListener(EntityUid receiver, TransformComponent xform, out EntityUid listener)
    {
        listener = receiver;
        if (HasComp<IntrinsicRadioReceiverComponent>(receiver))
            return true;

        if (!HasComp<HeadsetComponent>(receiver))
            return false;

        listener = xform.ParentUid;
        return listener.IsValid();
    }

    /// <summary>Whether the sender is clear of both limits; also forgets sends older than a minute.</summary>
    private bool Allowed(EntityUid sender)
    {
        var now = _timing.CurTime;
        var cooldown = TimeSpan.FromSeconds(_cfg.GetCVar(WGQuickSignalCVars.Cooldown));
        if (!_sent.TryGetValue(sender, out var times))
        {
            if (_sent.Count > 256)
                Prune(now, cooldown);

            _sent[sender] = times = new List<TimeSpan>();
        }

        // Before the old sends are forgotten, as the cooldown can be set past a minute.
        if (times.Count > 0 && now - times[^1] < cooldown)
            return false;

        times.RemoveAll(time => now - time > Window);
        return times.Count < _cfg.GetCVar(WGQuickSignalCVars.PerMinute);
    }

    private void Prune(TimeSpan now, TimeSpan cooldown)
    {
        var keep = cooldown > Window ? cooldown : Window;
        var stale = new List<EntityUid>();
        foreach (var (uid, times) in _sent)
        {
            if (times.Count == 0 || now - times[^1] > keep)
                stale.Add(uid);
        }

        foreach (var uid in stale)
        {
            _sent.Remove(uid);
        }
    }
}

/// <summary>How an attempt to send a quick signal ended.</summary>
public enum WGQuickSignalResult : byte
{
    Sent,
    Unknown,
    Disabled,
    Incapacitated,
    Cuffed,
    NoHands,
    NoRadio,
    NoCrew,
    TooSoon,
    NoSignal,
}
