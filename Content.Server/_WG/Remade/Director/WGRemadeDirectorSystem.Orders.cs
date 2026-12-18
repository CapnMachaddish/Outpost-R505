using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Remade.Structures;
using Content.Server._WG.Remade.Vents;
using Content.Server.NPC.HTN;
using Content.Shared.Damage;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Remade.Director;

/// <summary>
/// What a Remade's behaviour tree asks the Director (WGRemadeOrdersCompound): what it is on, where that is, and the
/// steps it does once it stands there. The Director still picks the orders and the places and keeps the clocks.
/// </summary>
public sealed partial class WGRemadeDirectorSystem : IMobJob
{
    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGRemadeOrder>();

    int IMobJob.Priority => 70;
    string IMobJob.JobName => "Remade";
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Order(mob).ToString();

    // A new mode or target is a new order: a plan made for the old one is dropped.
    int IMobJob.Revision(EntityUid mob) => TryComp<WGRemadeBehaviourComponent>(mob, out var behaviour)
        ? HashCode.Combine(behaviour.Mode, behaviour.Target)
        : 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
        => Goal(mob, out goal, out range);

    // Going into a vent or stopping to work puts the brain to sleep and drops the plan; MobJobStepOperator sees to that.
    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        switch (stage)
        {
            case nameof(WGRemadeOrder.Retreat):
                return EnterVent(mob) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Continuing;
            case nameof(WGRemadeOrder.Raise):
                BeginWork(mob);
                break;
            case nameof(WGRemadeOrder.Fetch):
                TakeCorpse(mob);
                break;
            case nameof(WGRemadeOrder.Drag):
                StashCorpse(mob);
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    private const float RetreatReach = 2.2f;

    /// <summary>The walk stops this far inside a step's reach, so the step finds itself there.</summary>
    private const float ReachSlack = 0.1f;

    /// <summary>What the Director has a Remade doing.</summary>
    public WGRemadeOrder Order(EntityUid remade)
    {
        if (!TryComp<WGRemadeBehaviourComponent>(remade, out var behaviour))
            return WGRemadeOrder.None;

        switch (behaviour.Mode)
        {
            case WGRemadeMode.Hunt:
                return WGRemadeOrder.Hunt;
            case WGRemadeMode.Stalk:
                return WGRemadeOrder.Stalk;
            case WGRemadeMode.Retreat:
                return WGRemadeOrder.Retreat;
            case WGRemadeMode.Guard:
                return WGRemadeOrder.Guard;
            case WGRemadeMode.Build:
                if (TryComp<WGRemadeBuildJobComponent>(remade, out var job))
                    return job.WorkUntil == null ? WGRemadeOrder.Raise : WGRemadeOrder.None;

                if (TryComp<WGRemadeHaulComponent>(remade, out var haul))
                {
                    return haul.Phase switch
                    {
                        WGHaulPhase.Fetch => WGRemadeOrder.Fetch,
                        WGHaulPhase.Drag => WGRemadeOrder.Drag,
                        _ => WGRemadeOrder.None,
                    };
                }

                return WGRemadeOrder.None;
            default:
                return WGRemadeOrder.None;
        }
    }

    /// <summary>
    /// Where the Director has pointed a Remade, and for an order with a step on arrival, how near the walk has to bring it.
    /// False when it has been pointed nowhere.
    /// </summary>
    public bool Goal(EntityUid remade, out EntityCoordinates coordinates, out float? reach)
    {
        coordinates = default;
        reach = null;
        if (!TryComp<WGRemadeBehaviourComponent>(remade, out var behaviour) || behaviour.Known is not { } known)
            return false;

        coordinates = known;
        reach = Order(remade) switch
        {
            WGRemadeOrder.Raise => WorkReach - ReachSlack,
            WGRemadeOrder.Fetch => HaulReach - ReachSlack,
            WGRemadeOrder.Drag => HaulVentReach - ReachSlack,
            WGRemadeOrder.Retreat => RetreatReach - ReachSlack,
            _ => (float?) null,
        };
        return true;
    }

    /// <summary>
    /// At the vent it ran for, a Remade goes in once no crewman is looking, mends a little and comes out far off later.
    /// False while it waits to be unseen, and once it has gone in.
    /// </summary>
    public bool EnterVent(EntityUid remade)
    {
        if (!TryComp<WGRemadeBehaviourComponent>(remade, out var behaviour)
            || behaviour.Mode != WGRemadeMode.Retreat
            || behaviour.Target is not { } vent
            || TerminatingOrDeleted(vent))
        {
            return true;
        }

        var at = Transform(vent).Coordinates;
        if (!Arrived(remade, at, RetreatReach))
            return true;

        // The sighting goes in even with eyes on it; that is the point of it.
        if (!behaviour.Sighting && SeenByCrew(at, CrewSight))
            return false;

        var grid = Transform(remade).GridUid;
        var destination = grid == null ? null : FarVent(grid.Value, vent);
        if (destination == null)
        {
            behaviour.Mode = WGRemadeMode.Hunt;
            return true;
        }

        if (TryComp<DamageableComponent>(remade, out var damageable))
            _damageable.TryChangeDamage(remade, damageable.Damage * -RetreatHeal, ignoreResistances: true);

        var now = _timing.CurTime;
        behaviour.AfterVent = WGRemadeMode.Hunt;
        var hold = CompOrNull<WGRemadeDirectorComponent>(CompOrNull<WGRemadeComponent>(remade)?.Source);
        var returnAt = now + TimeSpan.FromSeconds(_random.NextFloat(hold?.RetreatMin ?? 30f, hold?.RetreatMax ?? 60f));
        if (behaviour.Sighting && hold != null && hold.FirstWaveAt > returnAt)
            returnAt = hold.FirstWaveAt;

        behaviour.Sighting = false;
        if (!TryVentTravel(remade, vent, destination.Value, Transform(destination.Value).Coordinates, now, returnAt))
            behaviour.Mode = WGRemadeMode.Hunt;

        return false;
    }

    /// <summary>At its site, an Infector sent to raise a growth stops and starts on it. The Director sees the work through.</summary>
    public void BeginWork(EntityUid builder)
    {
        if (!TryComp<WGRemadeBuildJobComponent>(builder, out var job)
            || job.WorkUntil != null
            || !Arrived(builder, job.Site, WorkReach))
        {
            return;
        }

        job.WorkUntil = _timing.CurTime + TimeSpan.FromSeconds(_proto.Index(job.Kind).WorkSeconds);
        Freeze(builder);
    }

    /// <summary>By the corpse it was sent for, a hauler takes hold of it and turns for the vent.</summary>
    public void TakeCorpse(EntityUid hauler)
    {
        if (!TryComp<WGRemadeHaulComponent>(hauler, out var haul)
            || haul.Phase != WGHaulPhase.Fetch
            || !TryComp<WGRemadeBehaviourComponent>(hauler, out var behaviour)
            || TerminatingOrDeleted(haul.Corpse)
            || TerminatingOrDeleted(haul.Vent)
            || !Arrived(hauler, Transform(haul.Corpse).Coordinates, HaulReach))
        {
            return;
        }

        if (!_pulling.TryStartPull(hauler, haul.Corpse))
        {
            AbortHaul(hauler, haul, behaviour);
            return;
        }

        haul.Phase = WGHaulPhase.Drag;
        SetKnown(hauler, behaviour, Transform(haul.Vent).Coordinates, _timing.CurTime);
    }

    /// <summary>At the vent with the corpse in tow, a hauler lets go of it and goes in with it.</summary>
    public void StashCorpse(EntityUid hauler)
    {
        if (!TryComp<WGRemadeHaulComponent>(hauler, out var haul)
            || haul.Phase != WGHaulPhase.Drag
            || !TryComp<WGRemadeBehaviourComponent>(hauler, out var behaviour)
            || TerminatingOrDeleted(haul.Corpse)
            || TerminatingOrDeleted(haul.Vent)
            || !Arrived(hauler, Transform(haul.Vent).Coordinates, HaulVentReach))
        {
            return;
        }

        Stash(hauler, haul, behaviour, _timing.CurTime);
    }
}
