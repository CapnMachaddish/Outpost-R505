using Content.Server._WG.Numob;

namespace Content.Server.NPC.HTN;

/// <summary>Keeps an NPC whose planner throws: the error is logged once and planning backs off.</summary>
public sealed partial class HTNSystem
{
    [Dependency] private NumobSystem _wgNumob = default!;

    /// <summary>Seconds a failed NPC waits before it plans again.</summary>
    private const float WgPlanFailBackoff = 10f;

    /// <summary>Drops the failed planning job, logs the first failure of this NPC and delays its next plan.</summary>
    private void WgPlanFailed(EntityUid uid, HTNComponent comp, Exception exception)
    {
        comp.PlanningJob = null;
        comp.PlanningToken = null;
        comp.PlanAccumulator = WgPlanFailBackoff;

        var failed = EnsureComp<HTNPlanFailedComponent>(uid);
        failed.Failures++;
        if (failed.Failures == 1)
            Log.Error($"Planning failed for {ToPrettyString(uid)} on root {comp.RootTask.Task}; it retries every {WgPlanFailBackoff} s: {exception}");
    }
}
