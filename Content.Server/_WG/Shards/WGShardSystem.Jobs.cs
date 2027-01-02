using System.Diagnostics;
using System.Linq;
using Content.Shared._WG.Shards;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards;

/// <summary>
/// Spreads the work on zones over ticks. A job is written as if it were done in one go and yields wherever it can be
/// interrupted; every tick the jobs share one budget, and a different one goes first.
/// </summary>
public sealed partial class WGShardSystem
{
    /// <summary>Milliseconds of a tick that practice may take. Nobody is there yet to notice.</summary>
    private const double PracticeSliceMs = 25;

    /// <summary>The same for each zone in turn when all of them are saved at the end of a round.</summary>
    private const double HurrySliceMs = 100;

    /// <summary>What a job yields when its time in this tick is up, or when it has to wait.</summary>
    private readonly record struct NextTick;

    private sealed class Job(WGShard shard, IEnumerator<NextTick> work)
    {
        public readonly WGShard Shard = shard;
        public readonly IEnumerator<NextTick> Work = work;
        public bool Over;
    }

    private readonly List<Job> _jobs = new();
    private readonly List<Job> _done = new();
    private readonly Stopwatch _tick = new();
    private Job? _practice;
    private int _turn;

    private double Budget => _hurry ? HurrySliceMs : Ready || !_enabled ? _sliceMs : PracticeSliceMs;

    /// <summary>Whether this tick's time for zones is used up.</summary>
    private bool Spent => _tick.Elapsed.TotalMilliseconds >= Budget;

    private TimeSpan Left => TimeSpan.FromMilliseconds(Math.Max(0, Budget - _tick.Elapsed.TotalMilliseconds));

    private void Start(WGShard shard, IEnumerable<NextTick> work)
    {
        shard.Busy = true;
        shard.Fault = null;
        _jobs.Add(new Job(shard, work.GetEnumerator()));
    }

    private void RunJobs()
    {
        if (!Ready)
        {
            RunPractice();
            return;
        }

        if (!Listed)
            return;

        foreach (var shard in _released)
        {
            if (_shards.ContainsKey(shard.Id))
                Steer(shard);
        }

        _released.Clear();
        if (_jobs.Count == 0)
            return;

        _tick.Restart();
        _turn++;
        var count = _jobs.Count;
        for (var i = 0; i < count && !Spent; i++)
        {
            Step(_jobs[(_turn + i) % count]);
        }

        _done.Clear();
        _done.AddRange(_jobs.FindAll(job => job.Over));
        _jobs.RemoveAll(job => job.Over);
        foreach (var job in _done)
        {
            job.Shard.Busy = false;
            Steer(job.Shard);
        }
    }

    private void Step(Job job)
    {
        var collections = GC.CollectionCount(0);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = _tick.Elapsed.TotalMilliseconds;
        try
        {
            job.Over = !job.Work.MoveNext();
        }
        catch (Exception e)
        {
            job.Over = true;
            Recover(job.Shard, e);
        }

        job.Shard.Current?.Add(_tick.Elapsed.TotalMilliseconds - start, GC.CollectionCount(0) != collections,
            GC.GetAllocatedBytesForCurrentThread() - bytes);
    }

    /// <summary>Starts counting what the next piece of work on a zone costs.</summary>
    private static WGShardWork Count(WGShard shard, WGShardPhase phase)
    {
        return shard.Current = shard.Work[phase] = new WGShardWork();
    }

    /// <summary>
    /// After something went wrong halfway. A zone that is whole goes on as before. One that isn't is taken away, and its
    /// last file counts.
    /// </summary>
    private void Recover(WGShard shard, Exception e)
    {
        Log.Error($"Something went wrong with {shard} while {shard.State}: {e}");
        shard.Fault = e.Message;
        if (shard is { State: WGShardState.Blinking or WGShardState.Leaving, Emptying: false, Map: { } whole } && !TerminatingOrDeleted(whole))
        {
            if (shard.Goal == WGShardGoal.Stored)
                shard.Goal = WGShardGoal.Awake;
            Resume(shard, whole);
            return;
        }

        if (shard.Map is { } rest)
        {
            // Whoever sleeps there is in the file that counts now, if there is one.
            if (shard.File != null && shard.Goal != WGShardGoal.Gone)
                SendToSleep(rest);
            Evacuate(rest, false);
            QueueDel(rest);
        }

        FallBack(shard);
    }

    /// <summary>Stops everything where it is. A load takes back what it made; an unfinished file is left behind.</summary>
    private void DropJobs()
    {
        foreach (var job in _jobs)
        {
            job.Work.Dispose();
            job.Shard.Busy = false;
        }

        _jobs.Clear();
        _released.Clear();
        if (_practice == null)
            return;

        _practice.Work.Dispose();
        _practice = null;
    }

    /// <summary>Saves and loads a zone nobody sees until the server has compiled the code for it.</summary>
    private void RunPractice()
    {
        if (_practice == null)
        {
            var trips = _cfg.GetCVar(WGShardCVars.PracticeTrips);
            if (trips <= 0)
            {
                Ready = true;
                return;
            }

            var kind = new ProtoId<WGShardKindPrototype>(_cfg.GetCVar(WGShardCVars.PracticeKind));
            if (!_proto.HasIndex(kind))
            {
                Log.Error($"No zones to practise with: there is no wgShardKind \"{kind}\". The first loads will stop the server for a moment.");
                Ready = true;
                return;
            }

            // Always the same id, so a practice that was cut off is cleared away by the next one.
            var shard = new WGShard(Guid.Empty, kind, 1);
            _store.RemoveAll(shard.Id);
            _practice = new Job(shard, Practise(shard, trips).GetEnumerator());
        }

        _tick.Restart();
        Step(_practice);
        if (!_practice.Over)
            return;

        // One that went wrong may still have its map.
        if (_practice.Shard.Map is { } left && !TerminatingOrDeleted(left))
            Del(left);

        _store.RemoveAll(_practice.Shard.Id);
        _practice = null;
        Ready = true;
    }

    private IEnumerable<NextTick> Practise(WGShard shard, int trips)
    {
        var watch = Stopwatch.StartNew();
        foreach (var wait in Make(shard))
        {
            yield return wait;
        }

        // Bodies have most of the kinds of components there are, and each kind has code of its own to compile.
        foreach (var species in _proto.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart).ToList())
        {
            SpawnAttachedTo(species.Prototype, new EntityCoordinates(shard.Map!.Value, default));
            yield return default;
        }

        foreach (var wait in GoAndReturn(shard, trips, null))
        {
            yield return wait;
        }

        foreach (var wait in Remove(shard))
        {
            yield return wait;
        }

        Log.Info($"Practised {trips} trips to disk in {watch.Elapsed.TotalSeconds:0} s. The last load took {shard.Work.GetValueOrDefault(WGShardPhase.Load)}.");
    }

    /// <summary>
    /// Sends an awake zone to disk and back again and again, and reports what each trip cost. For measuring a server.
    /// </summary>
    public bool Travel(WGShard shard, int trips, Action<WGShard, int> report)
    {
        if (Keeps(shard) != WGShardKeep.Everything || shard.State != WGShardState.Awake || shard.Busy || shard.Map is not { } map || IsInhabited(map))
            return false;

        Start(shard, GoAndReturn(shard, trips, trip => report(shard, trip)));
        return true;
    }

    private IEnumerable<NextTick> GoAndReturn(WGShard shard, int trips, Action<int>? report)
    {
        for (var trip = 1; trip <= trips; trip++)
        {
            foreach (var wait in Leave(shard, returning: true))
            {
                yield return wait;
            }

            // Somebody came in, or it is to be deleted.
            if (shard.State != WGShardState.Stored || shard.Goal == WGShardGoal.Gone)
                yield break;

            foreach (var wait in Load(shard))
            {
                yield return wait;
            }

            report?.Invoke(trip);
            yield return default;
        }
    }
}
