using System.Linq;
using Content.Shared.GameTicking;
using Prometheus;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.EntityCensus;

/// <summary>
/// Counts the sound entities the server makes by sound file, so the most spawned prototype on the server can be traced
/// to what plays it. Goes to a gauge and a log line every <see cref="WGEntityCensusCVars.Interval"/>.
/// </summary>
public sealed partial class WGAudioCensusSystem : EntitySystem
{
    /// <summary>Files kept in the gauge and the log.</summary>
    private const int Top = 20;

    private static readonly Gauge FileGauge = Metrics.CreateGauge(
        "wg_audio_spawned_per_minute",
        "Sound entities made a minute, of the files played most since the count before",
        new GaugeConfiguration { LabelNames = ["file"] });

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<string, int> _made = new();
    private readonly HashSet<string> _labels = new();
    private TimeSpan _since;
    private float _interval;

    /// <summary>Sound entities made since the last report, by file.</summary>
    public IReadOnlyDictionary<string, int> Made => _made;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGEntityCensusCVars.Interval, value => _interval = value, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        EntityManager.EntityInitialized += OnInitialized;
        _since = _timing.CurTime;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityInitialized -= OnInitialized;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _made.Clear();
        _since = _timing.CurTime;
    }

    private void OnInitialized(Entity<MetaDataComponent> ent)
    {
        if (ent.Comp.EntityPrototype?.ID == "Audio" && TryComp<AudioComponent>(ent, out var audio))
            _made[audio.FileName] = _made.GetValueOrDefault(audio.FileName) + 1;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var span = _timing.CurTime - _since;
        if (_interval <= 0f || span.TotalSeconds < _interval)
            return;

        _since = _timing.CurTime;
        foreach (var label in _labels)
            FileGauge.RemoveLabelled(label);

        _labels.Clear();
        var top = _made.OrderByDescending(pair => pair.Value).Take(Top).ToList();
        foreach (var (file, count) in top)
        {
            FileGauge.WithLabels(file).Set(count / span.TotalMinutes);
            _labels.Add(file);
        }

        if (top.Count > 0)
            Log.Info($"Sound entities made over {span.TotalSeconds:F0} s: {_made.Values.Sum()}. {string.Join(", ", top.Select(pair => $"{pair.Key} {pair.Value}"))}.");

        _made.Clear();
    }
}
