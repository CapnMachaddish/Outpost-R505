using System.Linq;
using Content.Shared.Chemistry.Components.SolutionManager;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.EntityCensus;

/// <summary>
/// Counts solution entities by the name of the solution, since the entity census sees them all as one kind. Goes to a
/// gauge and a log line every <see cref="WGEntityCensusCVars.Interval"/>.
/// </summary>
public sealed partial class WGSolutionCensusSystem : EntitySystem
{
    /// <summary>Names kept in the gauge and the log.</summary>
    private const int Top = 20;

    private static readonly Gauge NameGauge = Metrics.CreateGauge(
        "wg_solution_entities",
        "Solution entities by the name of the solution, of the most numerous names",
        new GaugeConfiguration { LabelNames = ["solution"] });

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly HashSet<string> _labels = new();
    private TimeSpan _next;
    private float _interval;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGEntityCensusCVars.Interval, value => _interval = value, true);
    }

    /// <summary>Counts every solution entity by its solution's name, paused ones included.</summary>
    public Dictionary<string, int> Count()
    {
        var counts = new Dictionary<string, int>();
        var query = AllEntityQuery<ContainedSolutionComponent>();
        while (query.MoveNext(out var contained))
        {
            counts[contained.ContainerName] = counts.GetValueOrDefault(contained.ContainerName) + 1;
        }

        return counts;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_interval <= 0f || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + TimeSpan.FromSeconds(_interval);
        foreach (var label in _labels)
        {
            NameGauge.RemoveLabelled(label);
        }

        _labels.Clear();
        var counts = Count();
        var top = counts.OrderByDescending(pair => pair.Value).Take(Top).ToList();
        foreach (var (name, count) in top)
        {
            NameGauge.WithLabels(name).Set(count);
            _labels.Add(name);
        }

        if (top.Count > 0)
            Log.Info($"Solution entities: {counts.Values.Sum()}. {string.Join(", ", top.Select(pair => $"{pair.Key} {pair.Value}"))}.");
    }
}
