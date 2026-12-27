using System.Linq;
using Content.Shared._WG.GhostEvents;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.GhostEvents;

/// <summary>
/// Something a ghost may want to watch: what to orbit (an entity or a grid), a title, a short line under it, and since
/// when. <paramref name="AdminOnly"/> keeps it from ordinary ghosts. <paramref name="Other"/> is what else the line names.
/// <paramref name="Author"/> is the account behind a ghost's ping, for staff only. The registry fills in <paramref name="Key"/>.
/// </summary>
public readonly record struct WGLiveEvent(
    EntityUid Target,
    LocId Title,
    string? Detail,
    WGLiveEventUrgency Urgency,
    TimeSpan Started,
    bool AdminOnly = false,
    WGLiveEventKind Kind = WGLiveEventKind.Other,
    EntityUid? Other = null,
    WGLiveEventStakes Stakes = default,
    string? Author = null,
    string Key = "");

/// <summary>
/// What is worth watching now. Any system reports an event under a key of its own, written as kind, colon and the rest
/// ("ship-fight:4"), and renews it while it goes on. An event nobody renews lapses, and one whose target is gone ends.
/// </summary>
public sealed partial class WGLiveEventSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    private readonly Dictionary<string, Entry> _events = new();
    private readonly Dictionary<string, int> _shown = new();
    private readonly List<string> _over = new();
    private int _max;

    private readonly record struct Entry(WGLiveEvent Event, TimeSpan Until);

    /// <summary>Whether events are listed at all; a source needn't note anything while they aren't.</summary>
    public bool Enabled { get; private set; }

    /// <summary>The most events of one kind <see cref="Active"/> gives, for a source that would rather pick its own best.</summary>
    public int PerKind { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _events.Clear());
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        Subs.CVar(_cfg, WGLiveEventCVars.Max, value => _max = value, true);
        Subs.CVar(_cfg, WGLiveEventCVars.PerKind, value => PerKind = value, true);
        Subs.CVar(_cfg, WGLiveEventCVars.Enabled, OnEnabled, true);
    }

    private void OnEnabled(bool enabled)
    {
        Enabled = enabled;
        if (!enabled)
            _events.Clear();
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        Prune(_timing.CurTime);
    }

    /// <summary>
    /// Adds an event, or renews the one under the key with what it is like now. A renewed event keeps the start it was
    /// first reported with.
    /// </summary>
    public void Report(string key, WGLiveEvent ev, TimeSpan lasts)
    {
        if (!Enabled || lasts <= TimeSpan.Zero || TerminatingOrDeleted(ev.Target))
        {
            End(key);
            return;
        }

        var now = _timing.CurTime;
        if (_events.TryGetValue(key, out var known) && now < known.Until)
            ev = ev with { Started = known.Event.Started };

        _events[key] = new Entry(ev with { Key = key }, now + lasts);
    }

    /// <summary>Ends an event at once.</summary>
    public void End(string key)
    {
        _events.Remove(key);
    }

    /// <summary>
    /// The events to show now, most urgent first, then newest: at most <see cref="PerKind"/> of a kind and
    /// <see cref="WGLiveEventCVars.Max"/> in all. One about something that has hidden since it was reported is left out, and
    /// takes no place from the others.
    /// </summary>
    public IReadOnlyList<WGLiveEvent> Active(bool isAdmin)
    {
        Prune(_timing.CurTime);
        _shown.Clear();
        var active = new List<WGLiveEvent>();
        var ordered = _events
            .Where(pair => (isAdmin || !pair.Value.Event.AdminOnly) && !Hidden(pair.Value.Event))
            .OrderByDescending(pair => pair.Value.Event.Urgency)
            .ThenByDescending(pair => pair.Value.Event.Started)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal);
        foreach (var (key, entry) in ordered)
        {
            if (active.Count >= _max)
                break;

            var kind = KindOf(key);
            var shown = _shown.GetValueOrDefault(kind);
            if (shown >= PerKind)
                continue;

            _shown[kind] = shown + 1;
            active.Add(entry.Event);
        }

        return active;
    }

    /// <summary>Whether an event is still going on and may be told of now, whatever the caps say.</summary>
    public bool Shows(string key, bool isAdmin)
    {
        return _events.TryGetValue(key, out var entry)
            && _timing.CurTime < entry.Until
            && !TerminatingOrDeleted(entry.Event.Target)
            && (isAdmin || !entry.Event.AdminOnly)
            && !Hidden(entry.Event);
    }

    /// <summary>The event under a key, whoever may see it.</summary>
    public bool TryGet(string key, out WGLiveEvent ev)
    {
        var known = _events.TryGetValue(key, out var entry);
        ev = entry.Event;
        return known;
    }

    private bool Hidden(WGLiveEvent ev)
    {
        return _people.Hidden(ev.Target) || ev.Other is { } other && _people.Hidden(other);
    }

    private static string KindOf(string key)
    {
        var colon = key.IndexOf(':');
        return colon < 0 ? key : key[..colon];
    }

    private void Prune(TimeSpan now)
    {
        _over.Clear();
        foreach (var (key, entry) in _events)
        {
            if (now >= entry.Until || TerminatingOrDeleted(entry.Event.Target))
                _over.Add(key);
        }

        foreach (var key in _over)
        {
            _events.Remove(key);
        }
    }
}
