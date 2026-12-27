using Content.Server._WG.Drydock;
using Content.Server._WG.NpcCrew;
using Content.Shared._WG.GhostEvents;
using Robust.Shared.Configuration;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>Ships with players aboard that hit something at speed, and ships a drydock is breaking up.</summary>
public sealed partial class WGShipMishapEventSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;
    [Dependency] private WGShipFightEventSystem _fights = default!;

    /// <summary>How long a crash stays listed after the last blow.</summary>
    private static readonly TimeSpan CrashLasts = TimeSpan.FromSeconds(60);

    private float _crashSpeed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipCollisionEvent>(OnCollision);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        Subs.CVar(_cfg, WGLiveEventCVars.CrashSpeed, value => _crashSpeed = value, true);
    }

    private void OnCollision(ref WGShipCollisionEvent args)
    {
        if (args.ClosingSpeed < _crashSpeed)
            return;

        var (ship, other) = _people.CountAboard(args.Grid) > 0 ? (args.Grid, args.Other) : (args.Other, args.Grid);
        if (_people.CountAboard(ship) == 0 || !_people.IsVessel(ship) || _fights.IsFighting(ship) || _fights.IsFighting(other))
            return;

        var speed = (int) args.ClosingSpeed;
        var named = _people.IsVessel(other);
        var detail = named
            ? Loc.GetString("wg-live-event-crash-detail-ships", ("ship", _people.GridName(ship)), ("other", _people.GridName(other)), ("speed", speed))
            : Loc.GetString("wg-live-event-crash-detail", ("ship", _people.GridName(ship)), ("speed", speed));

        // A ship that hides counts for nothing, like whoever is aboard it.
        var both = named && !_people.Hidden(other);

        // One row for the pair, whichever of them reports the blow.
        var key = $"crash:{Math.Min(ship.Id, other.Id)}-{Math.Max(ship.Id, other.Id)}";
        _people.Report(ship, key, ship, "wg-live-event-crash", detail, WGLiveEventKind.Hazard, WGLiveEventUrgency.Notable, CrashLasts, named ? other : null,
            new WGLiveEventStakes(People: _people.CountAboard(ship) + (both ? _people.CountAboard(other) : 0), Ships: both ? 2 : 1));
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        var query = EntityQueryEnumerator<WGDrydockJobComponent>();
        while (query.MoveNext(out var job))
        {
            if (!job.Break || !job.Started || job.Total <= 0 || TerminatingOrDeleted(job.Ship))
                continue;

            var detail = Loc.GetString("wg-live-event-shipbreaking-detail",
                ("ship", _people.GridName(job.Ship)), ("percent", Math.Clamp(job.Done * 100 / job.Total, 0, 100)));
            _people.Report(job.Ship, $"shipbreaking:{job.Ship}", job.Ship, "wg-live-event-shipbreaking", detail, WGLiveEventKind.Hazard, WGLiveEventUrgency.Quiet, args.Lasts);
        }
    }
}
