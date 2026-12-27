using Content.Shared.CombatMode;
using Content.Shared.DoAfter;

namespace Content.Shared._WG.RaceSynth.Software;

/// <summary>Keeps a job going in one hand while the other does a second. Runs on both sides, so the client doesn't predict a stop.</summary>
public sealed partial class WGTwoHandsKeepSystem : EntitySystem
{
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private WGSynthJobSystem _jobs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTwoHandsComponent, WGDoAfterHandSwapEvent>(OnHandSwap);
    }

    /// <summary>A listed job goes on as long as the other hand does nothing, or one more listed job. In combat mode it stops.</summary>
    private void OnHandSwap(Entity<WGTwoHandsComponent> ent, ref WGDoAfterHandSwapEvent args)
    {
        var job = args.Job;
        if (job.InitialItem == null || _combat.IsInCombatMode(ent) || !_jobs.IsJob(job.Args) || !TryComp<DoAfterComponent>(ent, out var doAfters))
            return;

        string? otherHand = null;
        foreach (var other in doAfters.DoAfters.Values)
        {
            if (other.Index == job.Index || other.Cancelled || other.Completed || other.Args.Event is WGProgramLoadDoAfterEvent)
                continue;

            if (!_jobs.IsJob(other.Args))
                return;

            if (other.InitialHand == null || other.InitialHand == job.InitialHand)
                continue;

            if (otherHand != null && otherHand != other.InitialHand)
                return;

            otherHand = other.InitialHand;
        }

        args.Keep = true;
    }
}

/// <summary>Raised on the user of a job that is about to stop because another hand is active now.</summary>
[ByRefEvent]
public record struct WGDoAfterHandSwapEvent(Content.Shared.DoAfter.DoAfter Job, bool Keep = false);
