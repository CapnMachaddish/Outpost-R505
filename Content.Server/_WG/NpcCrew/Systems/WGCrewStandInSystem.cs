using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Components.Fire;
using Content.Server._WG.Numob;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.NpcCrew;
using Content.Shared.GameTicking;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Roles are who does a job first, not who alone may do it. When a ship's crew has nobody up and free for a job the
/// ship needs (repairs, fire fighting, medical care, the engineer's round where there is a plant, the guns where there
/// is a gunnery console), the fittest free hand aboard is given it and keeps it, whether or not the ship ever had the
/// role. The shuttle console passes on through <see cref="WGCrewObjectiveSystem"/>.
/// </summary>
public sealed partial class WGCrewStandInSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;
    [Dependency] private MobJobSystem _mobJobs = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;

    /// <summary>How often the crews are looked over.</summary>
    private static readonly TimeSpan Sweep = TimeSpan.FromSeconds(3);

    /// <summary>The skill a stand-in for repairs is given: repairs only, cargo stays the deckhands'.</summary>
    private const string RepairSkill = "Repair";

    /// <summary>The skill the deckhands repair with.</summary>
    private const string WorkSkill = "Maintenance";

    /// <summary>Hurt past which a crewman is no stand-in and no longer counts as holding a job down.</summary>
    private const float UnfitHurt = 0.99f;

    private enum Job : byte
    {
        Repair,
        Fire,
        Engineer,
        Medic,
    }

    private static readonly Job[] Jobs = Enum.GetValues<Job>();

    private readonly Dictionary<(EntityUid Grid, string Group), List<EntityUid>> _crews = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _crews.Clear());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Sweep;
        foreach (var list in _crews.Values)
        {
            list.Clear();
        }

        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var xform))
        {
            if (_crew.HomeGrid(uid, crew) is not { } home)
                continue;

            var key = (home, crew.Group);
            if (!_crews.TryGetValue(key, out var list))
                _crews[key] = list = new List<EntityUid>();

            if (xform.GridUid == home)
                list.Add(uid);
        }

        foreach (var (key, list) in _crews)
        {
            if (TerminatingOrDeleted(key.Grid) || list.Count == 0)
                continue;

            if (HasGunnery(key.Grid))
                CoverGuns(key.Grid, list);

            foreach (var job in Jobs)
            {
                if (job != Job.Engineer || _work.HasPlant(key.Grid))
                    Cover(list, job);
            }
        }
    }

    /// <summary>Whether the ship has a gunnery console to man.</summary>
    private bool HasGunnery(EntityUid grid)
    {
        var consoles = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Once nobody of the crew is up at the guns and the shuttle console is manned, the fittest free hand aboard takes the guns, and
    /// any fallen gunners stand down.
    /// </summary>
    private void CoverGuns(EntityUid grid, List<EntityUid> crew)
    {
        var piloted = false;
        EntityUid? best = null;
        var bestScore = float.MaxValue;
        foreach (var uid in crew)
        {
            if (!Fit(uid, out var hurt))
                continue;

            switch (Comp<WGCrewComponent>(uid).Duty)
            {
                case WGCrewDuties.Gunnery:
                    return;
                case WGCrewDuties.Pilot:
                    piloted = true;
                    continue;
                case WGCrewDuties.Guard:
                    break;
                default:
                    continue;
            }

            var score = hurt + (_mobJobs.TryGetActiveJob(uid, out _, out _) ? 1f : 0f);
            if (score >= bestScore)
                continue;

            best = uid;
            bestScore = score;
        }

        if (!piloted || best is not { } heir)
            return;

        foreach (var uid in crew)
        {
            if (Comp<WGCrewComponent>(uid).Duty == WGCrewDuties.Gunnery)
                _crew.SetDuty(uid, WGCrewDuties.Guard);
        }

        EnsureComp<WGGunnerDutyComponent>(heir);
        _crew.SetDuty(heir, WGCrewDuties.Gunnery);
        Log.Debug($"{ToPrettyString(heir)} takes over the guns of {ToPrettyString(grid)}.");
        _numob.TraceNote(heir, "stand-in", $"Guns of {GetNetEntity(grid).Id}");
    }

    /// <summary>
    /// Gives the job to the fittest free hand aboard when nobody who has it is up and free: a holder busy with other
    /// work doesn't keep the ship waiting.
    /// </summary>
    private void Cover(List<EntityUid> crew, Job job)
    {
        EntityUid? best = null;
        var bestHurt = float.MaxValue;
        foreach (var uid in crew)
        {
            if (!Fit(uid, out var hurt))
                continue;

            // The shuttle console and the guns keep their man: it neither covers the job nor counts as free for it.
            if (Comp<WGCrewComponent>(uid).Duty != WGCrewDuties.Guard)
                continue;

            var busy = _mobJobs.TryGetActiveJob(uid, out _, out _);

            // A holder who is up and free does the job, so nobody stands in for it.
            if (Holds(uid, job))
            {
                if (!busy)
                    return;

                continue;
            }

            // A hand with a job of its own is a stand-in only when nobody idle is.
            var score = hurt + (busy ? 1f : 0f);
            if (score >= bestHurt)
                continue;

            best = uid;
            bestHurt = score;
        }

        if (best is not { } standIn)
            return;

        switch (job)
        {
            case Job.Repair:
                _capabilities.Grant(standIn, RepairSkill);
                break;
            case Job.Fire:
                EnsureComp<WGCrewFireFighterComponent>(standIn);
                break;
            case Job.Engineer:
                EnsureComp<WGCrewEngineerComponent>(standIn);
                break;
            case Job.Medic:
                EnsureComp<WGCrewMedicComponent>(standIn);
                break;
        }

        _numob.TraceNote(standIn, "stand-in", job.ToString());
    }

    private bool Holds(EntityUid uid, Job job)
    {
        return job switch
        {
            Job.Repair => _capabilities.Has(uid, WorkSkill) || _capabilities.Has(uid, RepairSkill),
            Job.Fire => HasComp<WGCrewFireFighterComponent>(uid),
            Job.Medic => HasComp<WGCrewMedicComponent>(uid),
            _ => HasComp<WGCrewEngineerComponent>(uid),
        };
    }

    /// <summary>Whether the crewman is up, run by the AI and one who works at all.</summary>
    private bool Fit(EntityUid uid, out float hurt)
    {
        hurt = _numob.Hurt(uid);
        return hurt < UnfitHurt && _senses.IsFighting(uid, false) && !HasComp<ActorComponent>(uid)
               && _crew.GetEngagement(uid) != MobEngagement.Never;
    }
}
