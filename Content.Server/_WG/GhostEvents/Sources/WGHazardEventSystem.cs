using System.Linq;
using Content.Server._WG.SandMaw;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Anomaly.Components;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// Things about to go wrong, or going wrong, each found by its own rare component: anomalies by how near supercritical
/// they are, overheating and melted reactors, rooms venting into space with players aboard, and sand maws with a catch.
/// </summary>
public sealed partial class WGHazardEventSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;
    [Dependency] private WGShipFightEventSystem _fights = default!;

    private const float NotableSeverity = 0.5f;
    private const float UrgentSeverity = 0.9f;

    /// <summary>How long a reactor that melted while it was watched stays listed.</summary>
    private static readonly TimeSpan MeltdownMemory = TimeSpan.FromMinutes(5);

    /// <summary>How long a room that vented stays listed: the air is out in seconds, the trouble it makes isn't over.</summary>
    private static readonly TimeSpan BreachLasts = TimeSpan.FromSeconds(30);

    private readonly List<(Entity<AnomalyComponent> Anomaly, float Severity)> _anomalies = new();

    /// <summary>Reactors seen overheating, and when: one that was already slag when the round began is no news.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _hot = new();
    private readonly List<EntityUid> _venting = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _caught = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample, after: [typeof(WGShipFightEventSystem)]);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _hot.Clear());
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        Anomalies(args.Lasts);
        Reactors(args.Now, args.Lasts);
        Breaches();
        SandMaws(args.Lasts);
    }

    private void Anomalies(TimeSpan lasts)
    {
        _anomalies.Clear();
        var query = EntityQueryEnumerator<AnomalyComponent>();
        while (query.MoveNext(out var uid, out var anomaly))
        {
            _anomalies.Add(((uid, anomaly), HasComp<AnomalySupercriticalComponent>(uid) ? 1f : Math.Clamp(anomaly.Severity, 0f, 1f)));
        }

        var worst = _anomalies.OrderByDescending(found => found.Severity).ThenBy(found => found.Anomaly.Owner.Id);
        foreach (var (anomaly, severity) in _people.Shortlist(worst, found => found.Anomaly.Owner))
        {
            var urgency = severity >= UrgentSeverity ? WGLiveEventUrgency.Urgent
                : severity >= NotableSeverity ? WGLiveEventUrgency.Notable
                : WGLiveEventUrgency.Quiet;
            var detail = severity >= 1f
                ? Loc.GetString("wg-live-event-anomaly-detail-supercritical", ("name", Name(anomaly)))
                : Loc.GetString("wg-live-event-anomaly-detail", ("name", Name(anomaly)), ("percent", (int) (severity * 100f)));
            _people.Report(Transform(anomaly).GridUid, $"anomaly:{anomaly.Owner}", anomaly, "wg-live-event-anomaly", detail, WGLiveEventKind.Uncanny, urgency, lasts);
        }
    }

    private void Reactors(TimeSpan now, TimeSpan lasts)
    {
        var query = EntityQueryEnumerator<NuclearReactorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var reactor, out var xform))
        {
            var place = xform.GridUid is { } grid ? _people.GridName(grid) : Name(uid);
            if (reactor.Melted)
            {
                if (_hot.TryGetValue(uid, out var seen) && now - seen <= MeltdownMemory)
                    _people.Report(xform.GridUid, $"reactor:{uid}", uid, "wg-live-event-meltdown", place, WGLiveEventKind.Hazard, WGLiveEventUrgency.Urgent, lasts);

                continue;
            }

            if (reactor.Temperature < reactor.ReactorOverheatTemp)
            {
                _hot.Remove(uid);
                continue;
            }

            _hot[uid] = now;
            var detail = Loc.GetString("wg-live-event-reactor-detail", ("place", place), ("temperature", (int) reactor.Temperature));
            var urgency = reactor.Temperature >= reactor.ReactorFireTemp ? WGLiveEventUrgency.Urgent : WGLiveEventUrgency.Notable;
            _people.Report(xform.GridUid, $"reactor:{uid}", uid, "wg-live-event-reactor", detail, WGLiveEventKind.Hazard, urgency, lasts);
        }
    }

    private void Breaches()
    {
        _venting.Clear();
        _atmos.WGFindVenting(_people.Aboard, _venting);
        foreach (var grid in _venting)
        {
            // A ship being shot full of holes already has a row.
            if (_fights.IsFighting(grid))
                continue;

            var detail = Loc.GetString("wg-live-event-breach-detail", ("ship", _people.GridName(grid)), ("count", _people.CountAboard(grid)));
            _people.Report(grid, $"breach:{grid}", grid, "wg-live-event-breach", detail, WGLiveEventKind.Hazard, WGLiveEventUrgency.Notable, BreachLasts,
                stakes: new WGLiveEventStakes(People: _people.CountAboard(grid)));
        }
    }

    private void SandMaws(TimeSpan lasts)
    {
        _caught.Clear();
        var query = EntityQueryEnumerator<WGSandMawGripComponent>();
        while (query.MoveNext(out var grip))
        {
            if (TerminatingOrDeleted(grip.Maw) || !_people.TryGetPerson(grip.Victim, out _))
                continue;

            if (!_caught.TryGetValue(grip.Maw, out var victims))
                _caught[grip.Maw] = victims = new List<EntityUid>();

            victims.Add(grip.Victim);
        }

        foreach (var (maw, victims) in _caught)
        {
            var detail = Loc.GetString("wg-live-event-sand-maw-detail", ("count", victims.Count), ("name", Identity.Name(victims[0], EntityManager)));
            _people.Report(null, $"sand-maw:{maw}", maw, "wg-live-event-sand-maw", detail, WGLiveEventKind.Casualty, WGLiveEventUrgency.Urgent, lasts, victims[0],
                new WGLiveEventStakes(Downed: victims.Count));
        }
    }
}
