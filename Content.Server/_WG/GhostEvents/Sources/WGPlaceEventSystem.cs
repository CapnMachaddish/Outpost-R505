using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.VgContracts;
using Content.Shared._WG.GhostEvents;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// Planetary sites and stations with living players at them now, and players gathered close together. A place gets one
/// row: a fight there comes first, then a gathering, then the count of people.
/// </summary>
public sealed partial class WGPlaceEventSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGCloseCombatEventSystem _combat = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    private readonly Dictionary<EntityUid, int> _counts = new();

    /// <summary>The person in the middle of the gathering at each place or map, kept while the gathering lasts round them.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _middles = new();
    private readonly Dictionary<EntityUid, (WGLivePerson Middle, int Count)> _best = new();

    /// <summary>The rows of this look and the one before: a place whose row changes kind loses the old one at once.</summary>
    private HashSet<string> _rows = new();
    private HashSet<string> _oldRows = new();
    private int _sitePeople;
    private int _stationPeople;
    private int _gatheringPeople;
    private float _gatheringRange;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample, after: [typeof(WGCloseCombatEventSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _middles.Clear());
        Subs.CVar(_cfg, WGLiveEventCVars.SitePeople, value => _sitePeople = Math.Max(1, value), true);
        Subs.CVar(_cfg, WGLiveEventCVars.StationPeople, value => _stationPeople = Math.Max(1, value), true);
        Subs.CVar(_cfg, WGLiveEventCVars.GatheringPeople, value => _gatheringPeople = Math.Max(2, value), true);
        Subs.CVar(_cfg, WGLiveEventCVars.GatheringRange, value => _gatheringRange = value, true);
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        (_rows, _oldRows) = (_oldRows, _rows);
        _rows.Clear();
        FindGatherings();
        foreach (var (place, (middle, count)) in _best)
        {
            if (_combat.FightAt(place) || AlwaysBusy(place))
                continue;

            var detail = middle.Place is { } at
                ? Loc.GetString("wg-live-event-gathering-detail-place", ("count", count), ("place", _people.PlaceName(at)))
                : Loc.GetString("wg-live-event-gathering-detail", ("count", count));
            Report(middle.Grid, $"gathering:{place}", middle.Uid, "wg-live-event-gathering", detail, count, args.Lasts);
        }

        _counts.Clear();
        foreach (var person in _people.People)
        {
            if (person.Place is { } place)
                _counts[place] = _counts.GetValueOrDefault(place) + 1;
        }

        // The busiest of each; the registry would keep the newest instead.
        var busy = _counts
            .Where(pair => !_best.ContainsKey(pair.Key) && !_combat.FightAt(pair.Key) && !AlwaysBusy(pair.Key))
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key.Id)
            .ToList();
        var sites = busy.Where(pair => pair.Value >= _sitePeople && HasComp<WGPoiSignalComponent>(pair.Key));
        foreach (var (place, count) in _people.Shortlist(sites, pair => pair.Key))
        {
            ReportPlace(null, "site", place, "wg-live-event-site", count, args.Lasts);
        }

        var stations = busy.Where(pair => pair.Value >= _stationPeople && !HasComp<WGPoiSignalComponent>(pair.Key) && _people.IsStation(pair.Key));
        foreach (var (place, count) in _people.Shortlist(stations, pair => pair.Key))
        {
            ReportPlace(place, "station", place, "wg-live-event-station", count, args.Lasts);
        }

        foreach (var row in _oldRows)
        {
            if (!_rows.Contains(row))
                _events.End(row);
        }
    }

    private void Report(EntityUid? grid, string key, EntityUid target, LocId title, string detail, int count, TimeSpan lasts)
    {
        _rows.Add(key);
        _people.Report(grid, key, target, title, detail, WGLiveEventKind.Crowd, WGLiveEventUrgency.Quiet, lasts,
            stakes: new WGLiveEventStakes(People: count));
    }

    private void ReportPlace(EntityUid? grid, string kind, EntityUid place, LocId title, int count, TimeSpan lasts)
    {
        var detail = Loc.GetString("wg-live-event-place-detail", ("place", _people.PlaceName(place)), ("count", count));
        Report(grid, $"{kind}:{place}", place, title, detail, count, lasts);
    }

    /// <summary>Whether a place is one of Caelestinus Central's grids, where a crowd is no news.</summary>
    private bool AlwaysBusy(EntityUid place)
    {
        return CompOrNull<WGTradeStationComponent>(place)?.Id == WGVgContractSystem.Central;
    }

    /// <summary>
    /// The largest group at each place, or on each map away from any: the one with the most others in range, and how
    /// many they are together.
    /// </summary>
    private void FindGatherings()
    {
        _best.Clear();
        var people = _people.People;
        if (people.Count >= _gatheringPeople)
        {
            foreach (var person in people)
            {
                var count = 0;
                foreach (var other in people)
                {
                    if (other.Map == person.Map && other.Place == person.Place
                        && Vector2.DistanceSquared(other.Position, person.Position) <= _gatheringRange * _gatheringRange)
                        count++;
                }

                if (count < _gatheringPeople)
                    continue;

                // Whoever was in the middle stays the one to orbit, so the row holds still.
                var place = person.Place ?? person.Map;
                var middle = _middles.GetValueOrDefault(place);
                if (!_best.TryGetValue(place, out var best) || person.Uid == middle || best.Middle.Uid != middle && count > best.Count)
                    _best[place] = (person, count);
            }
        }

        _middles.Clear();
        foreach (var (place, best) in _best)
        {
            _middles[place] = best.Middle.Uid;
        }
    }
}
