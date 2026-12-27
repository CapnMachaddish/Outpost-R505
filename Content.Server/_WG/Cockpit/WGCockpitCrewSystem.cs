using System.Linq;
using System.Numerics;
using Content.Server.Medical.CrewMonitoring;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Cockpit;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cockpit;

/// <summary>
/// The cockpit's crew page: on a ship with a working crew monitor, the people that monitor has coordinates for, worst hurt
/// first. The list goes only to pilots with the page on show, and waypoints on it use the helm's own waypoint message.
/// </summary>
public sealed partial class WGCockpitCrewSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    /// <summary>How long a pilot counts as reading the page after their client last said so.</summary>
    private static readonly TimeSpan WatchTime = TimeSpan.FromSeconds(8);

    private TimeSpan _nextRefresh;

    /// <summary>Who has the page on show at which helm, and until when.</summary>
    private readonly Dictionary<(EntityUid Console, EntityUid Actor), TimeSpan> _watching = new();

    /// <summary>What each viewer of a helm was last told of its monitor, and whether they were told twice.</summary>
    private readonly Dictionary<(EntityUid Console, EntityUid Actor), (bool Available, bool Twice)> _told = new();

    private readonly Dictionary<EntityUid, CrewMonitoringConsoleComponent> _monitors = new();

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<WGCockpitCrewWatchMessage>(OnWatch);
        });
    }

    private void OnWatch(Entity<ShuttleConsoleComponent> ent, ref WGCockpitCrewWatchMessage args)
    {
        var key = (ent.Owner, args.Actor);
        var started = !_watching.ContainsKey(key);
        _watching[key] = _timing.CurTime + WatchTime;
        // Shown at the next tick instead of up to two seconds later.
        if (started)
            _nextRefresh = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextRefresh)
            return;

        _nextRefresh = now + RefreshInterval;
        var open = new HashSet<(EntityUid, EntityUid)>();
        _monitors.Clear();
        var found = false;
        var helms = EntityQueryEnumerator<ActiveUserInterfaceComponent, ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (!_ui.IsUiOpen(uid, ShuttleConsoleUiKey.Key) || xform.GridUid is not { } ship)
                continue;

            if (!found)
                FindMonitors();
            found = true;

            var available = _monitors.TryGetValue(ship, out var monitor);
            List<WGCockpitCrewEntry>? crew = null;
            foreach (var actor in _ui.GetActors(uid, ShuttleConsoleUiKey.Key).ToList())
            {
                var key = (uid, actor);
                open.Add(key);
                if (monitor != null && _watching.TryGetValue(key, out var until) && now < until)
                {
                    _told[key] = (true, true);
                    _ui.ServerSendUiMessage(uid, ShuttleConsoleUiKey.Key, new WGCockpitCrewMessage(true, crew ??= Crew(ship, monitor)), actor);
                    continue;
                }

                // A client can drop what arrives while its window is created, so news is sent a second time.
                var known = _told.TryGetValue(key, out var told) && told.Available == available;
                if (known && told.Twice)
                    continue;

                _told[key] = (available, known);
                _ui.ServerSendUiMessage(uid, ShuttleConsoleUiKey.Key, new WGCockpitCrewMessage(available, null), actor);
            }
        }

        foreach (var key in _told.Keys.Where(key => !open.Contains(key)).ToArray())
            _told.Remove(key);
        foreach (var key in _watching.Where(watch => now >= watch.Value).Select(watch => watch.Key).ToArray())
            _watching.Remove(key);
    }

    /// <summary>The working crew monitors bolted down aboard ships, one a ship.</summary>
    private void FindMonitors()
    {
        var query = EntityQueryEnumerator<CrewMonitoringConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var monitor, out var xform))
        {
            if (xform.GridUid is { } grid && xform.Anchored && !_monitors.ContainsKey(grid) && this.IsPowered(uid, EntityManager))
                _monitors[grid] = monitor;
        }
    }

    /// <summary>Who a monitor has a position for, the dead first, then by how badly hurt and how near.</summary>
    public List<WGCockpitCrewEntry> Crew(EntityUid ship, CrewMonitoringConsoleComponent monitor)
    {
        var at = _transform.GetMapCoordinates(ship);
        var crew = new List<WGCockpitCrewEntry>();
        foreach (var status in monitor.ConnectedSensors.Values)
        {
            if (status.Coordinates is not { } net)
                continue;

            var coordinates = GetCoordinates(net);
            if (!coordinates.IsValid(EntityManager))
                continue;

            var spot = _transform.ToMapCoordinates(coordinates);
            var here = spot.MapId == at.MapId;
            crew.Add(new WGCockpitCrewEntry(status.Name, status.Job, status.LocationName, status.IsAlive, status.DamagePercentage,
                here ? spot.Position : null, here ? (int) Vector2.Distance(spot.Position, at.Position) : 0));
        }

        return crew
            .OrderBy(person => person.Alive)
            .ThenByDescending(person => person.Damage ?? 0f)
            .ThenBy(person => person.Position == null)
            .ThenBy(person => person.Metres)
            .ToList();
    }
}
