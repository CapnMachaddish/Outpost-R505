using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.GhostEvents;
using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// The last player alive on a ship where others have died, and players in critical condition or dead who are being
/// operated on, by hand or in an autodoc.
/// </summary>
public sealed partial class WGCasualtyEventSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    /// <summary>How long a death aboard counts toward the ship's last one alive.</summary>
    private static readonly TimeSpan DeathMemory = TimeSpan.FromMinutes(10);

    /// <summary>How long after a surgical step the operation still counts as going on.</summary>
    private static readonly TimeSpan StepMemory = TimeSpan.FromSeconds(30);

    /// <summary>The deaths aboard a ship that make whoever is left the last one alive.</summary>
    private const int DeathsAboard = 2;

    /// <summary>Players' bodies, the ship each died aboard and when.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Ship, TimeSpan At)> _dead = new();
    private readonly Dictionary<EntityUid, TimeSpan> _patients = new();
    private readonly Dictionary<EntityUid, int> _deaths = new();
    private readonly HashSet<EntityUid> _living = new();
    private readonly List<EntityUid> _over = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _dead.Clear();
            _patients.Clear();
        });
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
        {
            _dead.Remove(args.Target);
            return;
        }

        if (_events.Enabled && IsPlayers(args.Target) && Transform(args.Target).GridUid is { } grid && !HasComp<MapComponent>(grid) && !_people.IsStation(grid))
            _dead[args.Target] = (grid, _timing.CurTime);
    }

    private bool IsPlayers(EntityUid body)
    {
        return _minds.TryGetMind(body, out _, out var mind) && mind.UserId != null;
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        LastAlive(args.Now, args.Lasts);
        FindPatients(args.Now);
        Operations(args.Now, args.Lasts);
    }

    private void LastAlive(TimeSpan now, TimeSpan lasts)
    {
        _deaths.Clear();
        _over.Clear();
        foreach (var (body, (ship, at)) in _dead)
        {
            if (TerminatingOrDeleted(body) || TerminatingOrDeleted(ship) || now - at > DeathMemory)
            {
                _over.Add(body);
                continue;
            }

            // A body carried off, or buried in space, is no longer aboard with them, and one that stealth hides isn't told of.
            var counts = Transform(body).GridUid == ship && !_people.Unseen(body);
            _deaths[ship] = _deaths.GetValueOrDefault(ship) + (counts ? 1 : 0);
        }

        foreach (var body in _over)
        {
            _dead.Remove(body);
        }

        foreach (var (ship, deaths) in _deaths)
        {
            var key = $"last-alive:{ship}";
            if (deaths < DeathsAboard || _people.CountAboard(ship) != 1 || !OneLeft(ship))
            {
                _events.End(key);
                continue;
            }

            var detail = Loc.GetString("wg-live-event-last-alive-detail", ("ship", _people.GridName(ship)), ("count", deaths));
            _people.Report(ship, key, ship, "wg-live-event-last-alive", detail, WGLiveEventKind.Casualty, WGLiveEventUrgency.Urgent, lasts,
                stakes: new WGLiveEventStakes(People: 1, Downed: deaths));
        }
    }

    /// <summary>
    /// Whether no more than one player's body aboard is alive, those whose players are disconnected or ghosting counted
    /// in. It goes through the round's minds, and only for a ship players have died on.
    /// </summary>
    private bool OneLeft(EntityUid ship)
    {
        _living.Clear();
        foreach (var person in _people.People)
        {
            if (person.Grid == ship)
                _living.Add(person.Uid);
        }

        var minds = AllEntityQuery<MindComponent>();
        while (minds.MoveNext(out var mind))
        {
            if (mind.UserId != null && mind.OwnedEntity is { } body && !TerminatingOrDeleted(body) && Transform(body).GridUid == ship
                && HasComp<MobStateComponent>(body) && !_mobState.IsDead(body))
                _living.Add(body);
        }

        return _living.Count <= 1;
    }

    /// <summary>Notes whoever is under the knife: only bodies with a do-after running are looked at, not every mob.</summary>
    private void FindPatients(TimeSpan now)
    {
        var busy = EntityQueryEnumerator<ActiveDoAfterComponent, DoAfterComponent>();
        while (busy.MoveNext(out _, out var doAfters))
        {
            foreach (var doAfter in doAfters.DoAfters.Values)
            {
                // The step is raised at the patient; its target is the body part.
                if (!doAfter.Cancelled && !doAfter.Completed && doAfter.Args.Event is SurgeryDoAfterEvent && doAfter.Args.EventTarget is { } patient)
                    _patients[patient] = now;
            }
        }

        var pods = EntityQueryEnumerator<WolfmedAutodocOccupantComponent>();
        while (pods.MoveNext(out var patient, out var occupant))
        {
            if (TryComp<AutodocComponent>(occupant.Pod, out var pod) && pod.State is AutodocState.Preparing or AutodocState.Step)
                _patients[patient] = now;
        }
    }

    private void Operations(TimeSpan now, TimeSpan lasts)
    {
        _over.Clear();
        foreach (var (patient, last) in _patients)
        {
            if (TerminatingOrDeleted(patient) || now - last > StepMemory)
            {
                _over.Add(patient);
                continue;
            }

            var dead = _mobState.IsDead(patient);
            if (!dead && !_mobState.IsCritical(patient) || !IsPlayers(patient))
            {
                _events.End(OperationKey(patient));
                continue;
            }

            if (_people.Unseen(patient))
                continue;

            var detail = Loc.GetString(dead ? "wg-live-event-operation-detail-dead" : "wg-live-event-operation-detail-critical",
                ("name", Identity.Name(patient, EntityManager)));
            _people.Report(Transform(patient).GridUid, OperationKey(patient), patient, "wg-live-event-operation", detail, WGLiveEventKind.Casualty, WGLiveEventUrgency.Notable,
                lasts, stakes: new WGLiveEventStakes(People: 1, Downed: 1));
        }

        foreach (var patient in _over)
        {
            _events.End(OperationKey(patient));
            _patients.Remove(patient);
        }
    }

    private static string OperationKey(EntityUid patient)
    {
        return $"operation:{patient}";
    }
}
