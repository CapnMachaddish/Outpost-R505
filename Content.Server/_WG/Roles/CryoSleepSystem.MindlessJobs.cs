using Content.Server._NF.Shuttles.Components;
using Content.Server.Station.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Network;

namespace Content.Server._NF.CryoSleep;

public sealed partial class CryoSleepSystem
{
    /// <summary>Whether a body is in cryogenic storage already.</summary>
    private bool WgIsStored(EntityUid body)
    {
        return _storageMap is { } stored && Transform(body).MapUid == stored;
    }

    /// <summary>
    /// Reopens the job of a body put away after its player ghosted or respawned out of it, which leaves it no mind to
    /// read the job from. As with a played body, only a job on an anchored station reopens.
    /// </summary>
    private void WgReopenMindlessJob(EntityUid body)
    {
        if (!TryComp<PlayerJobComponent>(body, out var job)
            || job.JobPrototype is not { } held
            || job.SpawnStation is not { } station
            || !HasComp<StationJobsComponent>(station)
            || !TryComp<StationDataComponent>(station, out var data))
            return;

        foreach (var grid in data.Grids)
        {
            if (!HasComp<ForceAnchorComponent>(grid))
                continue;

            _stationJobs.TryAdjustJobSlot(station, held, 1, clamp: true);
            return;
        }
    }

    /// <summary>Gives back the job of somebody who leaves the round for good, body and all, as when they go to sleep.</summary>
    public void WgGiveBackJob(EntityUid body, NetUserId user)
    {
        WgReopenMindlessJob(body);
        if (TryComp<PlayerJobComponent>(body, out var job) && job.SpawnStation is { } station && TryComp<StationJobsComponent>(station, out var jobs))
            _stationJobs.TryRemovePlayerJobs(station, user, jobs);
    }
}
