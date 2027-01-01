using Content.Server.Medical.SuitSensors;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.RoundSetup;

/// <summary>
/// The crew tracker's target (#1302). A crew member may point it at any crewmate; a member of a regular faction may
/// point it at any member of that faction, with or without a crew. Vagrants, TSF contractors, PDV freemen and
/// the Underground track only their own crew. It always points at the crew's leader, and at anyone else only while
/// their suit sensors give coordinates.
/// </summary>
public sealed partial class WGRoundSetupSystem
{
    [Dependency] private InventorySystem _trackInventory = default!;

    /// <summary>Companies that never track or are tracked faction-wide; their members track only their own crew.</summary>
    private static readonly HashSet<string> TrackRestrictedCompanies = new(StringComparer.Ordinal)
    {
        "TSFCivilian",
        "PDVCivilian", // the PDV Freeman, the Dynasty's TSF Contractor; not playable today
        "Underground",
        "WGUnderground",
    };

    /// <summary>Whom each player has pointed their tracker at, when not at its default.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _trackTargets = new();

    private static readonly TimeSpan TrackListCooldown = TimeSpan.FromSeconds(0.5);

    /// <summary>When each player may next ask whom they can track; the answer looks at every player.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _nextTrackList = new();

    private void InitializeTracking()
    {
        SubscribeNetworkEvent<WGCrewTrackListRequestEvent>(OnTrackListRequest);
        SubscribeNetworkEvent<WGCrewTrackSelectEvent>(OnTrackSelect);
        // Broadcast: the verb goes on the player's own body, whatever components it has.
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnTrackVerbs);
    }

    /// <summary>A faction member with no crew opens the picker from their own body.</summary>
    private void OnTrackVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target
            || !TryComp<ActorComponent>(args.User, out var actor)
            || CrewForBody(args.User) != null
            || TrackFaction(args.User) == null)
            return;

        var session = actor.PlayerSession;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-round-setup-track-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/dot.svg.192dpi.png")),
            Act = () => SendTrackList(session),
        });
    }

    private void OnTrackListRequest(WGCrewTrackListRequestEvent ev, EntitySessionEventArgs args)
    {
        SendTrackList(args.SenderSession);
    }

    private void SendTrackList(ICommonSession session)
    {
        if (session.AttachedEntity is not { } body
            || _nextTrackList.TryGetValue(session.UserId, out var next) && next > _timing.CurTime)
            return;

        _nextTrackList[session.UserId] = _timing.CurTime + TrackListCooldown;
        var options = new List<WGCrewTrackOption>();
        foreach (var target in TrackCandidates(body))
        {
            options.Add(new WGCrewTrackOption(GetNetEntity(target), Name(target)));
        }

        options.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        RaiseNetworkEvent(new WGCrewTrackListEvent(options, CrewForBody(body) != null), session.Channel);
    }

    private void OnTrackSelect(WGCrewTrackSelectEvent ev, EntitySessionEventArgs args)
    {
        var user = args.SenderSession.UserId;
        if (ev.Body is not { } net || !TryGetEntity(net, out var target)
            || args.SenderSession.AttachedEntity is not { } body || !CanTrack(body, target.Value))
        {
            _trackTargets.Remove(user);
            return;
        }

        _trackTargets[user] = target.Value;
    }

    /// <summary>The faction a body tracks within, or null for none or a restricted one.</summary>
    private string? TrackFaction(EntityUid body)
    {
        var company = CompOrNull<CompanyComponent>(body)?.CompanyName.Id;
        if (company == null || TrackRestrictedCompanies.Contains(company))
            return null;

        var faction = WGCompanyFamily.Of(company);
        return faction.Length == 0 ? null : faction;
    }

    /// <summary>Everyone a body may point its tracker at: its crewmates, then its faction's players.</summary>
    private HashSet<EntityUid> TrackCandidates(EntityUid body)
    {
        var found = new HashSet<EntityUid>();
        if (CrewForBody(body) is { } lobby)
        {
            foreach (var member in lobby.Members.Values)
            {
                if (member.Body is { } mate && mate != body && !TerminatingOrDeleted(mate))
                    found.Add(mate);
            }
        }

        if (TrackFaction(body) is { } faction)
        {
            foreach (var session in _players.Sessions)
            {
                if (session.Status == SessionStatus.InGame && session.AttachedEntity is { } other && other != body
                    && HasComp<MobStateComponent>(other) && TrackFaction(other) == faction)
                    found.Add(other);
            }
        }

        return found;
    }

    /// <summary>Whether a body may point its tracker at the target.</summary>
    private bool CanTrack(EntityUid body, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || target == body)
            return false;

        if (CrewForBody(body) is { } lobby)
        {
            foreach (var member in lobby.Members.Values)
            {
                if (member.Body == target)
                    return true;
            }
        }

        return TrackFaction(body) is { } faction && TrackFaction(target) == faction;
    }

    /// <summary>Whether the target's worn suit sensors are set to give coordinates.</summary>
    private bool SensorsGiveCoordinates(EntityUid target)
    {
        return _trackInventory.TryGetSlotEntity(target, "jumpsuit", out var suit)
            && TryComp<SuitSensorComponent>(suit, out var sensor)
            && sensor.User == target
            && sensor.Mode == SuitSensorMode.SensorCords;
    }

    /// <summary>
    /// The signal for a tracker pointed at the target, or "?" when it can't point there. The crew's leader is tracked
    /// whatever their suit sensors are set to.
    /// </summary>
    private WGCrewSignalEvent TrackSignal(EntityUid body, string crew, EntityUid? target, string name, bool atLeader = false,
        bool inCrew = true)
    {
        var origin = _crewTransform.GetWorldPosition(body);
        if (target is not { } tracked || TerminatingOrDeleted(tracked) || !atLeader && !SensorsGiveCoordinates(tracked))
            return new WGCrewSignalEvent(GetNetEntity(body), crew, name, WGCrewLeaderStatus.Unavailable, origin, null, atLeader, inCrew);

        if (Transform(body).MapID != Transform(tracked).MapID)
            return new WGCrewSignalEvent(GetNetEntity(body), crew, name, WGCrewLeaderStatus.Elsewhere, origin, null, atLeader, inCrew);

        var status = TryComp<MobStateComponent>(tracked, out var state) && state.CurrentState == MobState.Dead
            ? WGCrewLeaderStatus.Down
            : WGCrewLeaderStatus.Tracking;
        return new WGCrewSignalEvent(GetNetEntity(body), crew, name, status, origin,
            _crewTransform.GetWorldPosition(tracked) - origin, atLeader, inCrew);
    }

    /// <summary>The target a player has chosen, if they still may track it.</summary>
    private EntityUid? ChosenTarget(NetUserId user, EntityUid body)
    {
        if (!_trackTargets.TryGetValue(user, out var target))
            return null;

        if (CanTrack(body, target))
            return target;

        _trackTargets.Remove(user);
        return null;
    }
}
