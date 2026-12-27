using System.Linq;
using Content.Server._WG.BoardingAction.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.GhostEvents;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// Ships being boarded: players an NPC crew has turned on aboard its ship, an NPC raiding party aboard its prey, and a
/// hacking cable holding a ship. One row for each ship boarded.
/// </summary>
public sealed partial class WGBoardingEventSystem : EntitySystem
{
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    /// <summary>
    /// The players each ship's crew has raised the alarm over, while they are alive aboard. One who hides is kept and not
    /// counted: the crew raises no second alarm over them.
    /// </summary>
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _boarders = new();
    private readonly List<EntityUid> _over = new();

    /// <summary>The ships listed at this look and at the one before.</summary>
    private HashSet<EntityUid> _reported = new();
    private HashSet<EntityUid> _oldReported = new();

    /// <summary>Those whose row only admins see, for the other ship it names.</summary>
    private readonly HashSet<EntityUid> _secret = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGCrewAlertClearedEvent>(OnCleared);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _boarders.Clear());
    }

    /// <summary>Whether a ship was listed as boarded at the last look, for whoever may be told of the ship.</summary>
    public bool IsBoarded(EntityUid ship)
    {
        return _reported.Contains(ship) && !_secret.Contains(ship);
    }

    private void OnAlert(ref WGCrewAlertEvent args)
    {
        if (!_events.Enabled)
            return;

        foreach (var hostile in args.Hostiles)
        {
            // The hostiles of an alert can be ships as well.
            if (!HasComp<ActorComponent>(hostile) || Transform(hostile).GridUid != args.Grid || _people.IsStation(args.Grid))
                continue;

            if (!_boarders.TryGetValue(args.Grid, out var aboard))
                _boarders[args.Grid] = aboard = new HashSet<EntityUid>();

            aboard.Add(hostile);
        }
    }

    private void OnCleared(ref WGCrewAlertClearedEvent args)
    {
        _boarders.Remove(args.Grid);
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        (_reported, _oldReported) = (_oldReported, _reported);
        _reported.Clear();
        _secret.Clear();
        _over.Clear();
        foreach (var (ship, aboard) in _boarders)
        {
            aboard.RemoveWhere(boarder => TerminatingOrDeleted(boarder) || _mobState.IsDead(boarder) || Transform(boarder).GridUid != ship);
            if (aboard.Count == 0 || TerminatingOrDeleted(ship))
            {
                _over.Add(ship);
                continue;
            }

            var seen = aboard.Count(boarder => _people.TryGetPerson(boarder, out _));
            if (seen > 0)
                Report(ship, Loc.GetString("wg-live-event-boarding-detail-players", ("ship", _people.GridName(ship)), ("count", seen)), args.Lasts);
        }

        foreach (var ship in _over)
        {
            _boarders.Remove(ship);
        }

        var encounters = EntityQueryEnumerator<WGEncounterComponent>();
        while (encounters.MoveNext(out var encounter))
        {
            foreach (var raider in encounter.Ships.Values)
            {
                if (raider.Boarded is not { } prey || !Raiding(encounter, raider, prey))
                    continue;

                Report(prey, Loc.GetString("wg-live-event-boarding-detail-raid", ("ship", _people.GridName(prey)), ("other", _people.GridName(raider.Grid))), args.Lasts, raider.Grid);
            }
        }

        var hacked = EntityQueryEnumerator<WGHackedGridComponent>();
        while (hacked.MoveNext(out var ship, out var hack))
        {
            foreach (var hacker in hack.Hackers.Values)
            {
                if (TerminatingOrDeleted(hacker))
                    continue;

                Report(ship, Loc.GetString("wg-live-event-boarding-detail-hack", ("ship", _people.GridName(ship)), ("other", _people.GridName(hacker))), args.Lasts, hacker);
                break;
            }
        }

        foreach (var ship in _oldReported)
        {
            if (!_reported.Contains(ship))
                _events.End(Key(ship));
        }
    }

    /// <summary>
    /// Whether an encounter's raid still goes on. The raid's own clock is left as it was when the raider gives up, is
    /// taken away or its encounter ends, so it alone doesn't say.
    /// </summary>
    private bool Raiding(WGEncounterComponent encounter, WGEncounterShipState raider, EntityUid prey)
    {
        if (raider.RaidEnds == null || raider.Surrendered || raider.Removed || TerminatingOrDeleted(prey) || TerminatingOrDeleted(raider.Grid))
            return false;

        foreach (var boarder in raider.BoardingParty.Keys)
        {
            if (!TerminatingOrDeleted(boarder) && _mobState.IsAlive(boarder) && Transform(boarder).GridUid == prey)
                return true;
        }

        return encounter.Resolution == null && _docking.AreGridsDocked(raider.Grid, prey);
    }

    private void Report(EntityUid ship, string detail, TimeSpan lasts, EntityUid? other = null)
    {
        if (!_reported.Contains(ship) && _people.AdminPlace(other) && !_people.AdminPlace(ship))
            _secret.Add(ship);

        if (_reported.Add(ship))
            _people.Report(ship, Key(ship), ship, "wg-live-event-boarding", detail, WGLiveEventKind.Fight, WGLiveEventUrgency.Urgent, lasts, other,
                new WGLiveEventStakes(People: _people.CountAboard(ship), Ships: other == null ? 1 : 2));
    }

    private static string Key(EntityUid ship)
    {
        return $"boarding:{ship}";
    }
}
