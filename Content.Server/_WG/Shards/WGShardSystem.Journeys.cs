using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.Shards;

/// <summary>
/// People who go to another server with all they have, or come from it. The files of zones still have those who left since
/// they were written, and don't have those who came. The record of journeys in the database is right about both.
/// </summary>
public sealed partial class WGShardSystem
{
    [Dependency] private WGSideServerManager _side = default!;

    /// <summary>Reads and writes the record of journeys. Tests put their own in its place.</summary>
    internal Func<Task<HashSet<Guid>>> ReadInNoFile = default!;
    internal Func<IReadOnlyDictionary<Guid, WGJourneyEnd>, Task> WriteArrivals = default!;

    /// <summary>Whether this server has zones, and with them files that outlast a round.</summary>
    public bool Enabled => _enabled;

    /// <summary>Bodies that no file of this server counts for.</summary>
    private HashSet<Guid> _inNoFile = new();

    /// <summary>Journeys that led here on this run, with the body and its number, until a file has them.</summary>
    private readonly Dictionary<Guid, (Guid Number, EntityUid Body)> _arrived = new();

    /// <summary>What the record doesn't say yet: how journeys ended.</summary>
    private readonly Dictionary<Guid, WGJourneyEnd> _unsettled = new();

    private Dictionary<Guid, WGJourneyEnd> _settling = new();
    private Task _settlingTask = Task.CompletedTask;
    private TimeSpan _nextSettle;

    /// <summary>Reads who is in no file. Until it is known who this server is, there is no telling.</summary>
    private async Task ReadJourneys()
    {
        while (!_side.Known)
        {
            await Task.Delay(TimeSpan.FromSeconds(0.1));
        }

        _inNoFile = await ReadInNoFile();
    }

    /// <summary>Somebody has left for another server and is on its record. Their body here is to be deleted, and no file has them any more.</summary>
    public void Gone(NetUserId user, Guid body)
    {
        _inNoFile.Add(body);
        foreach (var journey in _arrived.Where(came => came.Value.Number == body).Select(came => came.Key).ToList())
        {
            _arrived.Remove(journey);
        }

        _sleepers.Remove(user);
        _returning.Remove(user);
    }

    /// <summary>Somebody has come from another server. Until their zone is saved, the record is all there is of them.</summary>
    public void Came(EntityUid body, Guid journey)
    {
        if (!_enabled || !TryComp<WGShardSleeperComponent>(body, out var sleeper) || sleeper.Body == Guid.Empty)
            return;

        _inNoFile.Add(sleeper.Body);
        _arrived[journey] = (sleeper.Body, body);
    }

    /// <summary>Goes over those who came, with everybody who is in the files that count since just now.</summary>
    private void Settle(HashSet<Guid> saved)
    {
        foreach (var (journey, (number, body)) in _arrived.ToList())
        {
            var kept = saved.Contains(number);
            if (!kept && !TerminatingOrDeleted(body))
                continue;

            // What they left behind is in the files. Without them it would be there twice after a crash.
            _arrived.Remove(journey);
            _unsettled[journey] = kept ? WGJourneyEnd.InFile : WGJourneyEnd.NoMore;
            if (kept)
                _inNoFile.Remove(number);
        }

        WriteSettled(true);
    }

    /// <summary>
    /// The round is over, and with it goes whoever came and could not be saved. The record still has them as they came, so
    /// they are unpacked again.
    /// </summary>
    private void SendBack()
    {
        foreach (var (journey, (_, body)) in _arrived)
        {
            _unsettled[journey] = TerminatingOrDeleted(body) ? WGJourneyEnd.NoMore : WGJourneyEnd.Again;
        }

        _arrived.Clear();
    }

    /// <summary>Puts that on the record. What the database didn't take is tried again after a while.</summary>
    private void WriteSettled(bool now = false)
    {
        if (!_settlingTask.IsCompleted)
            return;

        if (_settlingTask.IsCompletedSuccessfully)
        {
            foreach (var (journey, end) in _settling)
            {
                // It may have ended in another way since.
                if (_unsettled.GetValueOrDefault(journey) == end)
                    _unsettled.Remove(journey);
            }

            if (_settling.ContainsValue(WGJourneyEnd.Again))
            {
                var ev = new WGJourneysOpenEvent();
                RaiseLocalEvent(ref ev);
            }
        }
        else
        {
            Log.Error($"Could not write down who has settled in: {_settlingTask.Exception?.GetBaseException().Message}");
            _settlingTask = Task.CompletedTask;
        }

        _settling = new();
        if (_unsettled.Count == 0 || !now && _timing.CurTime < _nextSettle)
            return;

        _nextSettle = _timing.CurTime + AskAgain;
        var journeys = _unsettled.ToDictionary();
        _settling = journeys;
        _settlingTask = Task.Run(() => WriteArrivals(journeys));
    }

    /// <summary>Waits for that at the end, when there is no later.</summary>
    private void FinishSettling()
    {
        // What was under way may not have had all of it.
        for (var i = 0; i < 2 && _unsettled.Count > 0; i++)
        {
            WriteSettled(true);
            _settlingTask.ContinueWith(_ => { }).Wait(UnlistWait);
        }

        WriteSettled();
    }
}

/// <summary>Some who came from another server have to be unpacked again, as the round ended before they were saved.</summary>
[ByRefEvent]
public readonly record struct WGJourneysOpenEvent;
