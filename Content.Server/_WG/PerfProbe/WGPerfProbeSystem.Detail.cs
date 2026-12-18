using System.Linq;
using System.Threading;
using Content.Server._WG.Dormancy;
using Content.Server._WG.EntityCensus;
using Content.Server._WG.Performance;
using Content.Shared.NPC;
using Content.Shared.Projectiles;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.PerfProbe;

// The heavier tables: systems, components, prototypes, places, heap and client messages.
public sealed partial class WGPerfProbeSystem
{
    private const int TopSystems = 60;
    private const int TopCounts = 60;
    private const int TopChanges = 30;
    private const int TopMessages = 30;

    private readonly Dictionary<WGTickWatchSystem.Part, (double Sum, long Count)> _costs = new();
    private readonly Dictionary<string, (int Count, double Seconds)> _messages = new();
    private readonly WGCountHistory _componentHistory = new();
    private readonly Dictionary<string, int> _componentCounts = new();
    private (string Name, Type Type)[] _componentTypes = [];
    private TimeSpan _nextComponentMark;
    private TimeSpan? _detailFrom;
    private uint _detailTick;

    /// <summary>Marks every component's count once a minute, watched or not, so a change is known from the first look.</summary>
    private void MarkComponents()
    {
        if (_timing.CurTime < _nextComponentMark)
            return;

        _nextComponentMark = _timing.CurTime + TimeSpan.FromMinutes(1);
        CountComponents();
        _componentHistory.Mark(_componentCounts);
    }

    /// <summary>Counts every sort of component; each is a lookup, not a walk.</summary>
    private void CountComponents()
    {
        if (_componentTypes.Length == 0)
            _componentTypes = _factory.AllRegisteredTypes.Select(t => (_factory.GetComponentName(t), t)).ToArray();

        _componentCounts.Clear();
        foreach (var (name, type) in _componentTypes)
        {
            var count = EntityManager.Count(type);
            if (count > 0)
                _componentCounts[name] = count;
        }
    }

    private void UpdateDetail(TimeSpan now)
    {
        if (!Watched)
        {
            if (_detailFrom != null)
                DropDetail();
            return;
        }

        _census.Watch();
        if (_detailFrom is not { } from)
        {
            StartWindow(now);
            return;
        }

        if ((now - from).TotalSeconds < _detailInterval)
            return;

        Volatile.Write(ref _detail, BuildDetail(now - from));
        StartWindow(now);
    }

    private void DropDetail()
    {
        _detailFrom = null;
        _costs.Clear();
        _messages.Clear();
        Volatile.Write(ref _detail, null);
    }

    /// <summary>Remembers where every running total stands, for the next build to be measured from.</summary>
    private void StartWindow(TimeSpan now)
    {
        _detailFrom = now;
        _detailTick = _timing.CurTick.Value;
        foreach (var part in _tickWatch.Parts)
        {
            _costs[part] = (part.Timer.Sum, part.Timer.Count);
        }

        foreach (var (name, total) in _dispatch.Totals)
        {
            _messages[name] = total;
        }
    }

    private WGPerfDetail BuildDetail(TimeSpan window)
    {
        CountComponents();
        var flow = _census.Flow;
        var power = _power.GetStatistics();
        var heap = WGGcWatchSystem.Read();
        return new WGPerfDetail
        {
            At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            WindowMs = Round(window.TotalMilliseconds),
            Ticks = (int) (_timing.CurTick.Value - _detailTick),
            SystemsTimed = _systems.MetricsEnabled,
            Systems = Costs(),
            ComponentTypes = _componentCounts.Count,
            ComponentTotal = _componentCounts.Values.Sum(c => (long) c),
            Components = Pick(_componentCounts, _componentHistory, null),
            PrototypeKinds = flow.Counts.Count,
            Prototypes = Pick(flow.Counts, flow.History, flow),
            Walk = Walk(),
            World = new Dictionary<string, int>
            {
                ["maps"] = Count<MapComponent>(),
                ["grids"] = Count<MapGridComponent>(),
                ["awake_bodies"] = _physics.AwakeBodies.Count,
                ["projectiles"] = Count<ProjectileComponent>(),
                ["npcs"] = Count<ActiveNPCComponent>(),
                ["power_networks"] = power.CountNetworks,
                ["power_loads"] = power.CountLoads,
                ["power_supplies"] = power.CountSupplies,
                ["power_batteries"] = power.CountBatteries,
            },
            Atmos = _atmos.WGLastLoad()
                .Select(l => new WGPerfAtmos { Measure = l.Measure, Attended = l.Attended, Rest = l.Elsewhere })
                .ToArray(),
            Heap = new Dictionary<string, long>
            {
                ["gen0"] = heap.Gen0Bytes,
                ["gen1"] = heap.Gen1Bytes,
                ["gen2"] = heap.Gen2Bytes,
                ["loh"] = heap.LargeBytes,
                ["poh"] = heap.PinnedBytes,
                ["heap"] = heap.HeapBytes,
                ["fragmented"] = heap.FragmentedBytes,
                ["committed"] = heap.CommittedBytes,
            },
            Messages = Messages(),
            Pings = _players.Sessions.Select(s => (int) (s.Channel?.Ping ?? 0)).Order().ToArray(),
        };
    }

    private WGPerfCost[] Costs()
    {
        return _tickWatch.Parts
            .Where(p => p.Stage == null && _costs.ContainsKey(p))
            .Select(p => new WGPerfCost
            {
                Name = p.Name,
                Ms = Round((p.Timer.Sum - _costs[p].Sum) * 1000),
                Updates = p.Timer.Count - _costs[p].Count,
            })
            .Where(c => c.Updates > 0)
            .OrderByDescending(c => c.Ms)
            .Take(TopSystems)
            .ToArray();
    }

    private WGPerfMessage[] Messages()
    {
        return _dispatch.Totals
            .Select(pair =>
            {
                var was = _messages.GetValueOrDefault(pair.Key);
                return new WGPerfMessage
                {
                    Name = pair.Key,
                    Count = pair.Value.Count - was.Count,
                    Ms = Round((pair.Value.Seconds - was.Seconds) * 1000),
                };
            })
            .Where(m => m.Count > 0)
            .OrderByDescending(m => m.Ms)
            .Take(TopMessages)
            .ToArray();
    }

    /// <summary>The most numerous, the most changed and, for prototypes, the most spawned; the rest is a long tail.</summary>
    private static WGPerfCount[] Pick(Dictionary<string, int> counts, WGCountHistory history, WGPrototypeFlow? flow)
    {
        var ids = counts.OrderByDescending(p => p.Value).Take(TopCounts).Select(p => p.Key).ToHashSet();
        ids.UnionWith(counts
            .OrderByDescending(p => Math.Abs(history.SinceOldest(p.Key, p.Value)))
            .Take(TopChanges)
            .Select(p => p.Key));
        if (flow != null)
            ids.UnionWith(flow.MinuteSpawned.OrderByDescending(p => p.Value).Take(TopChanges).Select(p => p.Key));

        return ids
            .Select(id =>
            {
                var count = counts.GetValueOrDefault(id);
                return new WGPerfCount
                {
                    Name = id,
                    Count = count,
                    LastMinute = history.LastMinute(id),
                    TenMinutes = history.SinceOldest(id, count),
                    Spawned = flow?.MinuteSpawned.GetValueOrDefault(id) ?? 0,
                    Deleted = flow?.MinuteDeleted.GetValueOrDefault(id) ?? 0,
                };
            })
            .OrderByDescending(c => c.Count)
            .ToArray();
    }

    private WGPerfWalk? Walk()
    {
        if (_census.Last is not { } census)
            return null;

        return new WGPerfWalk
        {
            AgeMs = Round((_timing.CurTime - census.Taken).TotalMilliseconds),
            Total = census.Total,
            Contained = census.Contained,
            StasisGrids = census.StasisGrids,
            StasisEntities = census.StasisEntities,
            Kinds = Enumerable.Range(0, (int) WGCensusKind.Count)
                .Select(i => new WGPerfPlace
                {
                    Kind = ((WGCensusKind) i).ToString(),
                    Active = census.Kinds[i] - census.Paused[i],
                    Paused = census.Paused[i],
                })
                .ToArray(),
            Grids = census.Grids
                .Select(g => new WGPerfGrid { Name = g.Name, Kind = g.Kind.ToString(), Count = g.Count })
                .ToArray(),
            Maps = census.Maps
                .Select(m => new WGPerfGrid { Name = m.Name, Kind = "Map", Count = m.Count })
                .ToArray(),
        };
    }
}
