using Content.Shared._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio.Components;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// The crew's side of numob's radio (the Crew family's <c>Radio</c> trait). A report on numob's net reaches a crewman
/// only through a working crew headset on the crew intercom, and goes out only from one; each crewman it reaches tells
/// the crew's security of the hostile, and the sender says its contact line once on the intercom for anyone listening.
/// Lines a crewman says itself, such as a captain or shuttle console down or a boarder sighted, reach the radio operator and the
/// crew's security over the intercom itself.
/// </summary>
public sealed partial class WGCrewCommsSystem : EntitySystem
{
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    private (EntityUid Sender, EntityUid Target, EntityUid Radio, WGRadioLine? Incident)? _report;
    private readonly Dictionary<(EntityUid Grid, string Group, WGRadioLine? Kind, EntityUid Subject), TimeSpan> _incidents = new();
    private readonly List<(EntityUid Grid, string Group, WGRadioLine? Kind, EntityUid Subject)> _stale = new();

    /// <summary>The crews' own channel: what they tell each other stays off the channels players listen to.</summary>
    public const string Intercom = "WGCrewIntercom";

    /// <summary>The radio channel a company's ships keep their own traffic on, if it has one.</summary>
    public static string? FactionChannel(string? company)
    {
        // TSF Comms for the Federation; the Dynasty's people carry the Vanguard channel.
        return WGCompanyFamily.Of(company) switch
        {
            "TSF" => "Nfsd",
            "PDV" => "Freelance",
            "USSP" => "Ussp",
            _ => null,
        };
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ => _incidents.Clear());
        SubscribeLocalEvent<WGCrewRadioComponent, RadioReceiveEvent>(OnReceive);
        SubscribeLocalEvent<WGCrewComponent, MobCommsDeliverEvent>(OnDeliver);
        SubscribeLocalEvent<WGCrewComponent, MobCommsSentEvent>(OnSent);
    }

    /// <summary>
    /// A numob radio report passes between crew only from and to a working headset on the crew intercom, and only
    /// within crews that share their alerts. A crewman it reaches tells its crew's boarding rule of the hostile.
    /// </summary>
    private void OnDeliver(Entity<WGCrewComponent> ent, ref MobCommsDeliverEvent args)
    {
        if (args.Kind != MobCommsKind.Radio)
            return;

        var caller = CompOrNull<WGCrewComponent>(args.Caller);
        if (!ent.Comp.ShareAlerts || Headset(ent) == null
            || caller != null && (!caller.ShareAlerts || Headset(args.Caller) == null))
        {
            args.Cancelled = true;
            return;
        }

        if (TerminatingOrDeleted(args.Hostile))
            return;

        Note(ent.Comp, args.Hostile);
        EntityManager.System<WGCrewSecuritySystem>().ReceiveSighting(ent, args.Hostile);
    }

    /// <summary>
    /// A report: the sender says its line once on the intercom if it reached anyone, and it goes on to the crews of the
    /// other ships of its battlegroup.
    /// </summary>
    private void OnSent(Entity<WGCrewComponent> ent, ref MobCommsSentEvent args)
    {
        if (args.Kind != MobCommsKind.Radio || TerminatingOrDeleted(args.Hostile))
            return;

        if (args.Reached > 0)
            Say(ent, args.Hostile, null, forward: false);

        if (ent.Comp.ShareAlerts && Headset(ent) != null)
            RelayToBattlegroup(ent, args.Hostile, _transform.ToCoordinates(args.Position));
    }

    /// <summary>How long a report on the crew radio keeps a hostile known to a crewman who never saw it.</summary>
    private static readonly TimeSpan SightingTime = TimeSpan.FromSeconds(30);

    private void Note(WGCrewComponent crew, EntityUid hostile)
    {
        crew.RadioSightings[hostile] = _timing.CurTime + SightingTime;
    }

    /// <summary>Whether a recent report on the crew radio told this crewman of the hostile.</summary>
    public bool Knows(EntityUid uid, EntityUid hostile)
    {
        return TryComp<WGCrewComponent>(uid, out var crew)
               && crew.RadioSightings.TryGetValue(hostile, out var until) && _timing.CurTime < until;
    }

    /// <summary>
    /// Passes a hostile to every crewman of the other ships of the sender's battlegroup on its map who has a working
    /// headset: each learns of it and braces, and its crew's security hears of it. Nobody is sent: it can't walk there,
    /// and its ship keeps its orders.
    /// </summary>
    public void RelayToBattlegroup(Entity<WGCrewComponent> sender, EntityUid hostile, EntityCoordinates? at = null)
    {
        if (sender.Comp.Battlegroup.Length == 0 || TerminatingOrDeleted(hostile))
            return;

        var home = HomeGrid(sender, sender.Comp);
        var map = Transform(sender).MapID;
        var now = _timing.CurTime;
        var told = 0;
        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var xform))
        {
            if (crew.Battlegroup != sender.Comp.Battlegroup || xform.MapID != map || HomeGrid(uid, crew) == home
                || !crew.ShareAlerts || !_mobs.IsAlive(uid) || Headset(uid) == null)
                continue;

            Note(crew, hostile);
            _senses.Report(uid, hostile, at);
            if (TryComp<MobSensesComponent>(uid, out var senses))
                _senses.Brace(senses, now + BattlegroupBrace);
            EntityManager.System<WGCrewSecuritySystem>().ReceiveSighting(uid, hostile);
            told++;
        }

        _numob.TraceNote(sender, "radio", $"battlegroup {sender.Comp.Battlegroup} told {told} of {GetNetEntity(hostile).Id}");
    }

    /// <summary>How long a crewman on an allied ship stays braced after a report reaches it.</summary>
    private static readonly TimeSpan BattlegroupBrace = TimeSpan.FromSeconds(20);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextPrune)
            return;

        _nextPrune = now + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<WGCrewComponent>();
        while (query.MoveNext(out _, out var crew))
        {
            if (crew.RadioSightings.Count == 0)
                continue;

            _lapsed.Clear();
            foreach (var (seen, until) in crew.RadioSightings)
            {
                if (now >= until || TerminatingOrDeleted(seen))
                    _lapsed.Add(seen);
            }

            foreach (var seen in _lapsed)
            {
                crew.RadioSightings.Remove(seen);
            }
        }
    }

    private TimeSpan _nextPrune;
    private readonly List<EntityUid> _lapsed = new();

    /// <summary>The crew headset the crewman wears, if it is on and tuned to the crew intercom.</summary>
    private EntityUid? Headset(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "ears", out var headset)
            && TryComp<HeadsetComponent>(headset, out var radio) && radio.Enabled
            && HasComp<WGCrewRadioComponent>(headset)
            && TryComp<ActiveRadioComponent>(headset, out var active) && active.Channels.Contains(Intercom)
                ? headset
                : null;
    }

    /// <summary>
    /// Says a witnessed contact or incident over the crew intercom, which the crewmates who hear it pass to their radio
    /// operator and security. One line goes out per crew, kind and subject every ten seconds; true when this call sent
    /// it or an earlier witness already had, false when this crewman could not.
    /// </summary>
    public bool Report(EntityUid sender, EntityUid target, WGRadioLine? incident = null)
    {
        return Say(sender, target, incident, forward: true);
    }

    /// <summary>
    /// The intercom line itself. Only <paramref name="forward"/> lines are passed on by their hearers; a numob report's
    /// line is not, as numob's delivery already told them.
    /// </summary>
    private bool Say(EntityUid sender, EntityUid target, WGRadioLine? incident, bool forward)
    {
        if (!TryComp<WGCrewComponent>(sender, out var crew) || !crew.ShareAlerts || !_mobs.IsAlive(sender)
            || incident == null && (_timing.CurTime < crew.NextReport
                || !EntityManager.System<WGCrewSecuritySystem>().IsBoardingCandidate(target))
            || Headset(sender) is not { } headset)
            return false;
        // A crew that doesn't call for help keeps its losses off the air.
        if (!crew.CallsForHelp && incident is WGRadioLine.CaptainDown or WGRadioLine.HelmDown)
            return false;
        var now = _timing.CurTime;
        PruneIncidents(now);
        var key = (HomeGrid(sender, crew), crew.Group, incident, target);
        if (_incidents.TryGetValue(key, out var until) && now < until)
            return true;
        _incidents[key] = now + TimeSpan.FromSeconds(10);
        crew.NextReport = now + TimeSpan.FromSeconds(10);
        if (forward && incident == null && TryComp<MobCommsComponent>(sender, out var comms)
            && comms.NextReport < crew.NextReport)
            comms.NextReport = crew.NextReport;
        var previous = _report;
        _report = null;
        if (forward)
            _report = (sender, target, headset, incident);
        try
        {
            // Such a crew passes an attack on as a plain contact, never as a cry of hostile fire. A hostile off the
            // ship, such as another ship's gunner, is fire taken, not a contact aboard.
            var aboard = Transform(target).GridUid is { } on && on == HomeGrid(sender, crew);
            var line = incident switch
            {
                WGRadioLine.Mayday when crew.CallsForHelp => "wg-crew-radio-contact-under-fire",
                WGRadioLine.CaptainDown or WGRadioLine.HelmDown => "wg-crew-radio-contact-down",
                null when !aboard && crew.CallsForHelp => "wg-crew-radio-contact-under-fire",
                null when !aboard => null,
                _ => "wg-crew-radio-contact",
            };
            if (line == null)
                return true;

            _radio.SendRadioMessage(sender, Loc.GetString(line, ("target", Name(target))), Intercom, headset);
        }
        finally
        {
            _report = previous;
        }
        return true;
    }

    private EntityUid HomeGrid(EntityUid uid, WGCrewComponent crew) => crew.Post?.EntityId ?? Transform(uid).GridUid ?? EntityUid.Invalid;

    /// <summary>Drops lapsed one-line-per-subject records once enough have piled up.</summary>
    private void PruneIncidents(TimeSpan now)
    {
        if (_incidents.Count < 64)
            return;

        _stale.Clear();
        foreach (var (key, until) in _incidents)
        {
            if (until <= now)
                _stale.Add(key);
        }

        foreach (var key in _stale)
            _incidents.Remove(key);
    }

    private void OnReceive(Entity<WGCrewRadioComponent> ent, ref RadioReceiveEvent args)
    {
        if (_report is not { } report || args.MessageSource != report.Sender || args.RadioSource != report.Radio
            || args.Channel.ID != Intercom
            || !TryComp<HeadsetComponent>(ent, out var receiver) || !receiver.Enabled
            || !TryComp<WGCrewComponent>(report.Sender, out var sender))
            return;
        var wearer = Transform(ent).ParentUid;
        if (!TryComp<WGCrewComponent>(wearer, out var crew) || !crew.ShareAlerts || !_mobs.IsAlive(wearer)
            || crew.Group != sender.Group
            || HomeGrid(wearer, crew) != HomeGrid(report.Sender, sender)
            || !_inventory.TryGetSlotEntity(wearer, "ears", out var equipped) || equipped != ent.Owner)
            return;
        if (report.Incident is { } incident)
            EntityManager.System<WGRadioOperatorSystem>().ReceiveIncident(wearer, report.Target, incident);
        if (report.Incident is WGRadioLine.CaptainDown or WGRadioLine.HelmDown)
            return;
        // What the listener's senses make of the hostile is numob's; the crew's boarding rule and radio officer still
        // hear of it.
        Note(crew, report.Target);
        EntityManager.System<WGCrewSecuritySystem>().ReceiveSighting(wearer, report.Target);
    }
}
