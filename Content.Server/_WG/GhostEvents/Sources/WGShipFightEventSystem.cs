using System.Linq;
using Content.Server._WG.AdsIncursion.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.ReaverCampaign.Components;
using Content.Server._WG.ShipShields;
using Content.Shared._WG.GhostEvents;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// Ships whose guns hit each other's hulls or shields. Ships that share a fight, through any of them, are one event.
/// A hit costs a few lookups; the rest is done at each look.
/// </summary>
public sealed partial class WGShipFightEventSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    private readonly List<Fight> _fights = new();
    private readonly Dictionary<EntityUid, Fight> _byShip = new();
    private readonly List<EntityUid> _gone = new();
    private int _nextId;
    private int _minHits;
    private TimeSpan _quiet;

    private sealed class Fight
    {
        public int Id;
        public string Key => $"ship-fight:{Id}";
        public int Hits;
        public TimeSpan Last;

        /// <summary>Whether ordinary ghosts were last shown nothing of it: all its ships are cloaked, or its row is for admins.</summary>
        public bool Secret;

        /// <summary>The ship to orbit, kept while it is in the fight.</summary>
        public EntityUid Target;

        /// <summary>Every ship in it, and when it last hit or was hit.</summary>
        public readonly Dictionary<EntityUid, TimeSpan> Ships = new();

        /// <summary>Those that have been hit.</summary>
        public readonly HashSet<EntityUid> Struck = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldHit);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _fights.Clear();
            _byShip.Clear();
        });
        Subs.CVar(_cfg, WGLiveEventCVars.ShipFightHits, value => _minHits = value, true);
        Subs.CVar(_cfg, WGLiveEventCVars.ShipFightSeconds, value => _quiet = TimeSpan.FromSeconds(value), true);
    }

    /// <summary>Whether a ship is in a fight that is listed for every ghost, so it needs no other row.</summary>
    public bool IsFighting(EntityUid ship)
    {
        return _byShip.TryGetValue(ship, out var fight) && fight.Hits >= _minHits && !fight.Secret;
    }

    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        Hit(args.Grid, args.AttackerGrid);
    }

    private void OnShieldHit(ref WGShipShieldAttackedEvent args)
    {
        Hit(args.Grid, args.AttackerGrid);
    }

    private void Hit(EntityUid victim, EntityUid attacker)
    {
        if (victim == attacker || !_events.Enabled)
            return;

        // Rocks, wrecks and the ground are shot at too, and that is no fight.
        if (!_byShip.TryGetValue(victim, out var fight) && !_people.IsVessel(victim))
            return;

        if (_byShip.TryGetValue(attacker, out var other))
            fight = fight == null || fight == other ? other : Merge(fight, other);

        if (fight == null)
            _fights.Add(fight = new Fight { Id = _nextId++ });

        var now = _timing.CurTime;
        fight.Hits++;
        fight.Last = now;
        fight.Struck.Add(victim);
        Join(fight, victim, now);

        // A free-flying mech is no grid, and fights all the same. A gun on a rock or on the ground goes unnamed.
        if (other != null || _people.IsVessel(attacker) || !HasComp<MapGridComponent>(attacker) && !TerminatingOrDeleted(attacker))
            Join(fight, attacker, now);
    }

    private void Join(Fight fight, EntityUid ship, TimeSpan now)
    {
        fight.Ships[ship] = now;
        _byShip[ship] = fight;
    }

    /// <summary>Two fights a hit has joined go on as the older one.</summary>
    private Fight Merge(Fight first, Fight second)
    {
        var (kept, dropped) = first.Id < second.Id ? (first, second) : (second, first);
        foreach (var (ship, last) in dropped.Ships)
        {
            Join(kept, ship, last);
        }

        kept.Struck.UnionWith(dropped.Struck);
        kept.Hits += dropped.Hits;
        _events.End(dropped.Key);
        _fights.Remove(dropped);
        return kept;
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        for (var i = _fights.Count - 1; i >= 0; i--)
        {
            var fight = _fights[i];
            Prune(fight, args.Now);
            if (fight.Struck.Count == 0 || args.Now - fight.Last > _quiet)
            {
                foreach (var ship in fight.Ships.Keys)
                {
                    _byShip.Remove(ship);
                }

                _events.End(fight.Key);
                _fights.RemoveAt(i);
                continue;
            }

            if (fight.Hits < _minHits)
                continue;

            if (PickTarget(fight))
            {
                Report(fight, args.Lasts);
                continue;
            }

            fight.Secret = true;
            _events.End(fight.Key);
        }
    }

    private void Prune(Fight fight, TimeSpan now)
    {
        _gone.Clear();
        foreach (var (ship, last) in fight.Ships)
        {
            if (now - last > _quiet || TerminatingOrDeleted(ship))
                _gone.Add(ship);
        }

        foreach (var ship in _gone)
        {
            fight.Ships.Remove(ship);
            fight.Struck.Remove(ship);
            _byShip.Remove(ship);
        }
    }

    /// <summary>
    /// Keeps the ship to orbit, or takes one that was hit, with players aboard for choice. Never a cloaked one, and a
    /// station whose warp is for admins only when there is nothing else.
    /// </summary>
    private bool PickTarget(Fight fight)
    {
        if (fight.Ships.ContainsKey(fight.Target) && !_people.Hidden(fight.Target) && !_people.AdminPlace(fight.Target))
            return true;

        fight.Target = fight.Ships.Keys
            .Where(ship => !_people.Hidden(ship))
            .OrderBy(ship => _people.AdminPlace(ship))
            .ThenByDescending(ship => _people.CountAboard(ship) > 0)
            .ThenByDescending(ship => fight.Struck.Contains(ship))
            .ThenBy(ship => ship.Id)
            .FirstOrDefault();
        return fight.Target.IsValid();
    }

    private void Report(Fight fight, TimeSpan lasts)
    {
        var target = fight.Target;
        var others = fight.Ships.Keys
            .Where(ship => ship != target)
            .OrderBy(ship => _people.Hidden(ship))
            .ThenBy(ship => _people.AdminPlace(ship))
            .ThenBy(ship => ship.Id)
            .ToList();
        EntityUid? other = others.Count > 0 ? others[0] : null;
        fight.Secret = _people.AdminPlace(target) || _people.AdminPlace(other);

        // The line counts no cloaked ship, and no admins' station unless the row is for them.
        var more = others.Skip(1).Count(ship => !_people.Hidden(ship) && (fight.Secret || !_people.AdminPlace(ship)));
        var oneSided = fight.Struck.Count == 1 && fight.Struck.Contains(target);
        var title = fight.Struck.Any(ship => !_people.Hidden(ship) && (fight.Secret || !_people.AdminPlace(ship)) && IsStronghold(ship)) ? "wg-live-event-stronghold"
            : oneSided ? "wg-live-event-ship-under-fire"
            : "wg-live-event-ship-fight";
        var name = _people.GridName(target);
        var detail = other is not { } against
            ? name
            : Loc.GetString(oneSided ? "wg-live-event-ship-under-fire-detail" : "wg-live-event-ship-fight-detail",
                ("ship", name), ("other", _people.GridName(against)), ("more", more));
        var urgency = fight.Ships.Keys.Any(ship => _people.CountAboard(ship) > 0) ? WGLiveEventUrgency.Urgent : WGLiveEventUrgency.Notable;
        var seen = fight.Ships.Keys.Where(ship => !_people.Hidden(ship) && (fight.Secret || !_people.AdminPlace(ship))).ToList();
        var stakes = new WGLiveEventStakes(People: seen.Sum(ship => _people.CountAboard(ship)), Ships: seen.Count);
        _people.Report(target, fight.Key, target, title, detail, WGLiveEventKind.Fight, urgency, lasts, other, stakes);
    }

    /// <summary>Whether a ship belongs to a Reaver stronghold, an ADS node or the dreadnought.</summary>
    private bool IsStronghold(EntityUid ship)
    {
        return TryComp<WGEncounterGridComponent>(ship, out var member)
               && (HasComp<WGReaverStrongholdComponent>(member.Encounter) || HasComp<WGAdsNodeComponent>(member.Encounter)
                   || HasComp<WGAdsDreadnoughtComponent>(member.Encounter));
    }
}
