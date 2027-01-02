using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Robust.Shared;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._WG.Shards;

/// <summary>
/// The list of zones that outlives the server: one row for each, with the file that counts. A save puts its file on disk
/// first and changes the row after, so whenever the server dies there is a whole file that counts, the old or the new.
/// </summary>
public sealed partial class WGShardSystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerDbEntryManager _entry = default!;

    /// <summary>Round starts whose files are kept, so that a rollback finds them. The panel keeps as many snapshots.</summary>
    private const int KeepRounds = 12;

    /// <summary>How long the files of a deleted zone stay, and files no row knows of.</summary>
    private static readonly TimeSpan KeepGone = TimeSpan.FromDays(7);

    /// <summary>Zones that are saved side by side at the end of a round.</summary>
    private const int AtOnce = 4;

    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(10);

    /// <summary>How long a server that stops waits for the rows of deleted zones.</summary>
    private static readonly TimeSpan UnlistWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ClockEvery = TimeSpan.FromMinutes(1);

    /// <summary>Changes the rows of some zones, all or none. Tests put a database that fails in its place.</summary>
    internal Func<IReadOnlyCollection<WolfgateShard>, Task> WriteRows = default!;

    /// <summary>Deleted zones whose rows don't say so yet, with what they are to say.</summary>
    private readonly Dictionary<Guid, (WGShard Shard, WolfgateShard Row)> _unlisting = new();

    private Task? _reading;
    private TimeSpan _nextClock;
    private TimeSpan _nextUnlist;
    private TimeSpan _nextNotes;
    private int _server;

    /// <summary>Set while everything is saved in one go, with nobody left to notice.</summary>
    private bool _hurry;

    /// <summary>Whether the list has been read. Until then no zone is made or loaded.</summary>
    public bool Listed { get; private set; }

    #region Reading and writing it

    /// <summary>Reads the list, and goes on asking for it until the database answers.</summary>
    private async Task ReadRegister()
    {
        while (!Listed)
        {
            try
            {
                _server = (await _entry.ServerEntity).Id;
                await ReadJourneys();
                await TakeOver(await _db.GetShardsAsync(_server));
                Listed = true;
                NoteRound();
                LetIn();
                return;
            }
            catch (Exception e)
            {
                Log.Error($"Could not read the list of zones. Trying again in {AskAgain.TotalSeconds:0} seconds: {e}");
            }

            await Task.Delay(AskAgain);
        }
    }

    private async Task TakeOver(List<WolfgateShard> rows)
    {
        var now = DateTime.UtcNow;
        var known = new HashSet<Guid>();
        foreach (var row in rows)
        {
            if (row.DeletedAt is { } deleted)
            {
                if (now - deleted < KeepGone)
                {
                    known.Add(row.Id);
                    continue;
                }

                _store.RemoveAll(row.Id);
                await _db.DeleteShardAsync(row.Id);
                continue;
            }

            known.Add(row.Id);
            var there = _store.Files(row.Id);
            var shard = new WGShard(row.Id, row.Kind, row.Seed) { State = WGShardState.Stored, Goal = WGShardGoal.Stored, Things = row.Things };
            shard.Files.AddRange(Names(row.Files).Where(name => name != row.File && there.Contains(name)));
            shard.Files.Add(row.File);
            shard.Rounds.AddRange(Names(row.Rounds).Where(there.Contains));
            foreach (var (file, people) in JsonSerializer.Deserialize<Dictionary<string, Dictionary<Guid, Guid>>>(row.People) ?? new())
            {
                shard.People[file] = people;
            }

            foreach (var (file, note) in JsonSerializer.Deserialize<Dictionary<string, string>>(row.Notes) ?? new())
            {
                shard.Notes[file] = note;
            }

            // After a rollback this is what was noted at that time.
            shard.Note = shard.Notes.GetValueOrDefault(row.File, "");
            _shards[row.Id] = shard;

            if (!there.Contains(row.File))
            {
                shard.Fault = "Its file is missing.";
                Log.Error($"{shard} has no file {row.File} on disk. Older ones: {(shard.Files.Count > 1 ? string.Join(", ", shard.Files.SkipLast(1)) : "none")}.");
            }

            // What a save that never got to count left behind, or a rollback. Kept for a while in case somebody wants it.
            foreach (var stray in there.Where(name => !shard.Files.Contains(name) && !shard.Rounds.Contains(name) && WGShardStore.Age(name, now) > KeepGone))
            {
                _store.Remove(row.Id, stray);
            }
        }

        foreach (var id in _store.Folders().Where(id => !known.Contains(id) && _store.Files(id).All(name => WGShardStore.Age(name, now) > KeepGone)))
        {
            _store.RemoveAll(id);
        }

        // Whose newest body is where shows only once all of them are known.
        foreach (var shard in _shards.Values)
        {
            ListSleepers(shard, false, NoPeople.Keys);
        }

        Log.Info($"{_shards.Count} zones on disk.");
    }

    private static IEnumerable<string> Names(string json) => JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();

    /// <summary>What the list says of a zone that has these files, of which the last one counts.</summary>
    private WolfgateShard Row(WGShard shard, List<string> files, DateTime? deleted = null)
    {
        // Only what is written is left out here. Should the row not change, the zone goes by the files it has.
        var people = shard.People.Where(pair => files.Contains(pair.Key) || shard.Rounds.Contains(pair.Key)).ToDictionary();
        return new WolfgateShard
        {
            Id = shard.Id,
            ServerId = _server,
            Kind = shard.Kind,
            Seed = shard.Seed,
            File = files[^1],
            Files = JsonSerializer.Serialize(files),
            Rounds = JsonSerializer.Serialize(shard.Rounds),
            People = JsonSerializer.Serialize(people),
            Notes = JsonSerializer.Serialize(shard.Notes.Where(pair => files.Contains(pair.Key) || shard.Rounds.Contains(pair.Key)).ToDictionary()),
            Things = shard.Things,
            ChangedAt = DateTime.UtcNow,
            DeletedAt = deleted,
        };
    }

    /// <summary>
    /// Changes the rows of some zones, all of them or none. It gets done whether or not this thread has time for it, since
    /// the end of a round waits for it right here.
    /// </summary>
    private Task List(IReadOnlyCollection<WGShard> shards, DateTime? deleted = null)
    {
        return List(shards, shards.Select(shard => Row(shard, shard.Files, deleted)).ToList());
    }

    private Task List(IReadOnlyCollection<WGShard> shards, IReadOnlyList<WolfgateShard> rows)
    {
        var last = Task.WhenAll(shards.Select(shard => shard.Listing));
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        Task listing;
        try
        {
            listing = WriteAfter(last, rows);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        foreach (var shard in shards)
        {
            shard.Listing = listing;
        }

        return listing;
    }

    /// <summary>Waits for the last change of the same rows, or an older one could land on top of a newer.</summary>
    private async Task WriteAfter(Task last, IReadOnlyList<WolfgateShard> rows)
    {
        await last.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (rows.Count > 0)
            await WriteRows(rows).ConfigureAwait(false);
    }

    /// <summary>
    /// Notes something of a zone. It goes with the file that counts now and with those after it, so a zone that is put back to an
    /// older file has its older note too.
    /// </summary>
    public void SetNote(WGShard shard, string note)
    {
        shard.Note = note;
        WriteNotes(new[] { shard });
    }

    /// <summary>
    /// Puts new notes on the list. Not while a zone is being saved: its row would go back to the old file. It gets the note
    /// with the new one, or the next time this is looked at. What the database didn't take is tried again after a while.
    /// </summary>
    private void WriteNotes(IEnumerable<WGShard> shards)
    {
        if (!Listed)
            return;

        var again = _timing.CurTime >= _nextNotes;
        var changed = shards.Where(shard => shard is { Joint: null, Busy: false, File: { } file } && _shards.ContainsKey(shard.Id)
                                            && (shard.Notes.GetValueOrDefault(file, "") != shard.Note || again && shard.Listing.IsFaulted)).ToList();
        if (changed.Count == 0)
            return;

        if (again)
            _nextNotes = _timing.CurTime + AskAgain;

        foreach (var shard in changed)
        {
            shard.Notes[shard.File!] = shard.Note;
        }

        List(changed).ContinueWith(task => Log.Error($"Could not write down what was noted of {string.Join(", ", changed)}: {task.Exception}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Makes the files of a joint save the ones that count, and loosens the ties between its zones.</summary>
    private IEnumerable<NextTick> MakeCount(WGJointSave joint)
    {
        foreach (var made in joint.Files)
        {
            var size = made.Writer.Written.GetAwaiter().GetResult();
            _store.Commit(made.Shard.Id, made.Name);
            made.Shard.Things = made.Things;
            made.Shard.People[made.Name] = made.People;
            made.Shard.Notes[made.Name] = made.Shard.Note;
            Log.Debug($"Saved {made.Shard}, {made.Things} things, {size / 1024} KB: {made.Shard.Work[WGShardPhase.Save]}");
        }

        foreach (var wait in MakeCount(joint.Files.ConvertAll(made => (made.Shard, made.Name))))
        {
            yield return wait;
        }

        foreach (var member in joint.Members)
        {
            member.Tied.Clear();
        }

        // Whoever got past the gates while the rows were changed is in the file of the zone they left.
        foreach (var (one, other) in joint.Late)
        {
            one.Tied.Add(other);
            other.Tied.Add(one);
        }
    }

    /// <summary>Makes files the ones that count, on the list and then here, and lets go of files that are no longer needed.</summary>
    private IEnumerable<NextTick> MakeCount(IReadOnlyCollection<(WGShard Shard, string File)> made)
    {
        var changes = new List<(WGShard Shard, List<string> Files, List<string> Spare, bool IsNew)>();
        foreach (var (shard, file) in made)
        {
            // The list never names a file that isn't there, so the spare ones leave it first and the disk after.
            var files = shard.Files.Where(name => name != file).Append(file).ToList();
            var spare = files.SkipLast(_keepFiles).Where(name => !shard.Rounds.Contains(name)).ToList();
            files.RemoveAll(spare.Contains);
            changes.Add((shard, files, spare, !shard.Files.Contains(file)));
        }

        // The zone the server practises with is on no list.
        var listed = changes.FindAll(change => _shards.ContainsKey(change.Shard.Id));
        if (listed.Count > 0)
        {
            // Should this fail, the files stay where they are all the same: the rows may have been changed and the answer lost.
            var listing = List(listed.ConvertAll(change => change.Shard), listed.ConvertAll(change => Row(change.Shard, change.Files)));
            while (!listing.IsCompleted)
            {
                yield return default;
            }

            if (listing.IsFaulted)
                throw new InvalidOperationException("The list of zones could not be changed, so the last files still count.", listing.Exception);
        }

        // An older file that is put back has nobody who came since.
        var written = listed.FindAll(change => change.IsNew);
        if (written.Count > 0)
            Settle(written.SelectMany(change => change.Shard.People.GetValueOrDefault(change.Files[^1], NoPeople).Keys).ToHashSet());

        foreach (var (shard, files, spare, isNew) in changes)
        {
            var before = PeopleOnDisk(shard).Keys.ToList();
            shard.Files.Clear();
            shard.Files.AddRange(files);
            foreach (var name in shard.People.Keys.Where(name => !files.Contains(name) && !shard.Rounds.Contains(name)).ToList())
            {
                shard.People.Remove(name);
            }

            foreach (var name in shard.Notes.Keys.Where(name => !files.Contains(name) && !shard.Rounds.Contains(name)).ToList())
            {
                shard.Notes.Remove(name);
            }

            if (_shards.ContainsKey(shard.Id))
                ListSleepers(shard, isNew, before);
            foreach (var name in spare)
            {
                _store.Remove(shard.Id, name);
            }
        }
    }

    /// <summary>
    /// Marks a zone as deleted. Its row and files stay for a week, so that a rollback can bring it back. One that was never
    /// saved is on no list and leaves nothing.
    /// </summary>
    private void Unlist(WGShard shard)
    {
        if (shard.File == null)
        {
            _store.RemoveAll(shard.Id);
            return;
        }

        var row = Row(shard, shard.Files, DateTime.UtcNow);
        _unlisting[shard.Id] = (shard, row);
        List(new[] { shard }, new[] { row });
    }

    /// <summary>Marks deleted zones again whose rows could not be changed. Unmarked, they would be back after a restart.</summary>
    private void UnlistAgain()
    {
        if (_unlisting.Count == 0 || _timing.CurTime < _nextUnlist)
            return;

        _nextUnlist = _timing.CurTime + AskAgain;
        foreach (var (id, (shard, row)) in _unlisting.ToList())
        {
            if (shard.Listing.IsCompletedSuccessfully)
            {
                _unlisting.Remove(id);
                continue;
            }

            if (!shard.Listing.IsFaulted)
                continue;

            Log.Error($"{shard} is still on the list. Trying again in {AskAgain.TotalSeconds:0} seconds: {shard.Listing.Exception?.GetBaseException().Message}");
            List(new[] { shard }, new[] { row });
        }
    }

    /// <summary>Puts an older file of a zone in force. The zone has to be on disk. False if it isn't or there is no such file.</summary>
    public bool Rewind(WGShard shard, string file)
    {
        if (shard.State != WGShardState.Stored || shard.Busy || !_store.Files(shard.Id).Contains(file))
            return false;

        Start(shard, GoBack(shard, file));
        return true;
    }

    private IEnumerable<NextTick> GoBack(WGShard shard, string file)
    {
        foreach (var wait in MakeCount(new[] { (shard, file) }))
        {
            yield return wait;
        }

        // What was noted since belongs to the newer files.
        if (shard.Notes.TryGetValue(file, out var note))
            shard.Note = note;
    }

    /// <summary>The files a zone could go back to, oldest first.</summary>
    public IReadOnlyList<string> FilesOf(WGShard shard) => _store.Files(shard.Id).Order(StringComparer.Ordinal).ToList();

    #endregion

    #region The end of a round or of the server

    /// <summary>
    /// Saves every zone that is awake, in one go. Called when a round ends and when the server stops, while everything
    /// is still there. The server does nothing else until it is over.
    /// </summary>
    public void SaveAllNow()
    {
        try
        {
            SaveAll();
        }
        catch (Exception e)
        {
            // Whoever stops the server has the database and more to close after this.
            Log.Error($"Saving the zones at the end went wrong: {e}");
        }
        finally
        {
            _hurry = false;
        }
    }

    private void SaveAll()
    {
        DropJobs();
        WriteNotes(_shards.Values);

        // One that was being deleted is deleted, though its map is still there in part. If somebody left it since it was saved,
        // they have to be in another file first.
        var parting = new List<WGShard>();
        foreach (var shard in _shards.Values.Where(shard => shard.Goal == WGShardGoal.Gone).ToList())
        {
            if (HasToPart(shard))
                parting.Add(shard);
            else
                Forget(shard);
        }

        var watch = Stopwatch.StartNew();
        var waiting = new Queue<WGShard>();
        foreach (var shard in _shards.Values)
        {
            // One that was being taken apart has its file already. One that was still being built has nobody in it.
            if (shard.State is WGShardState.Awake or WGShardState.Blinking or WGShardState.Leaving
                && shard is { Emptying: false, Map: { } map }
                && (shard.Goal != WGShardGoal.Gone || parting.Contains(shard))
                && !TerminatingOrDeleted(map))
                waiting.Enqueue(shard);
        }

        var count = waiting.Count;
        var had = waiting.ToDictionary(shard => shard, shard => shard.File);
        var saves = new List<Job>();
        _hurry = true;
        while (waiting.Count > 0 || saves.Count > 0)
        {
            // While one zone is written on another thread, the next is read here.
            while (saves.Count < AtOnce && waiting.TryDequeue(out var next))
            {
                // One it is tied to has taken it along.
                if (next.File != had[next])
                    continue;

                _maps.SetPaused(next.Map!.Value, true);
                next.Fault = null;
                saves.Add(new Job(next, Save(next, next.Map.Value).GetEnumerator()));
            }

            var began = watch.Elapsed;
            foreach (var save in saves)
            {
                _tick.Restart();
                try
                {
                    save.Over = !save.Work.MoveNext();
                }
                catch (Exception e)
                {
                    save.Over = true;
                    save.Shard.Fault = e.Message;
                    count--;
                    Log.Error($"{save.Shard} could not be saved at the end, so its last file counts: {e}");
                }
            }

            saves.RemoveAll(save => save.Over);
            if (watch.Elapsed - began < TimeSpan.FromMilliseconds(1))
                Thread.Sleep(1);
        }

        _hurry = false;
        if (count > 0)
            Log.Info($"Saved {count} zones at the end in {watch.Elapsed.TotalSeconds:0.0} s.");

        foreach (var shard in parting)
        {
            if (had.TryGetValue(shard, out var file) && shard.File != file)
            {
                Forget(shard);
                continue;
            }

            Log.Error($"{shard} was to be deleted, but whoever left it is in no other file. It stays as it was last saved.");
            shard.Goal = WGShardGoal.Stored;
        }

        Task.WhenAll(_unlisting.Values.Select(gone => gone.Shard.Listing)).ContinueWith(_ => { }).Wait(UnlistWait);
        foreach (var (shard, _) in _unlisting.Values.Where(gone => !gone.Shard.Listing.IsCompletedSuccessfully))
        {
            Log.Error($"{shard} is still on the list and will be back if the server stops now: {shard.Listing.Exception?.GetBaseException().Message}");
        }

        SendBack();
        FinishSettling();
        if (_enabled)
            WriteClock();
    }

    /// <summary>Notes which file of each zone a new round starts with, so that it is still there if the round is rolled back.</summary>
    private void NoteRound()
    {
        var noted = new List<WGShard>();
        foreach (var shard in _shards.Values)
        {
            if (shard.File is not { } file || shard.Rounds.LastOrDefault() == file)
                continue;

            shard.Rounds.Remove(file);
            shard.Rounds.Add(file);
            if (shard.Rounds.Count > KeepRounds)
                shard.Rounds.RemoveRange(0, shard.Rounds.Count - KeepRounds);

            noted.Add(shard);
        }

        List(noted).ContinueWith(task => Log.Error($"Could not note the files of the new round: {task.Exception}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    #endregion

    #region The clock

    /// <summary>
    /// Has the server's clock carry on from where the last run left it. Many machines and cooldowns are saved with the time
    /// they are due. On a clock that starts over, those would wait for as long as the last server had been up.
    /// </summary>
    internal void ReadClock()
    {
        if (_store.ReadClock() is not { } last)
            return;

        // It is written down once a minute, so it may have run on a little.
        var start = (int) Math.Ceiling((last + ClockEvery).TotalSeconds);
        if (start <= _cfg.GetCVar(CVars.NetTimeStartOffset))
            return;

        // The engine sets its clock by this once more before the first tick. Until then the first round is already being
        // set up, and that has to see the same time.
        _cfg.SetCVar(CVars.NetTimeStartOffset, start);
        _timing.TimeBase = (TimeSpan.FromSeconds(start), GameTick.First);
        Log.Info($"The clock carries on at {_timing.CurTime}.");
    }

    private void WriteClock()
    {
        _store.WriteClock(_timing.CurTime);
        _nextClock = _timing.CurTime + ClockEvery;
    }

    #endregion

    /// <summary>Loses everything in memory, as if the server had been killed, and reads the list again. For tests.</summary>
    internal void Killed()
    {
        DropJobs();

        // What was on its way to the database gets there or doesn't. It can't arrive after the next server has read it.
        Task.WhenAll(_shards.Values.Select(shard => shard.Listing)).ContinueWith(_ => { }).Wait();
        foreach (var shard in _shards.Values)
        {
            if (shard.Map is { } map)
                Del(map);
        }

        _shards.Clear();
        _sleepers.Clear();
        _returning.Clear();
        _early.Clear();
        _unlisting.Clear();
        _settlingTask.ContinueWith(_ => { }).Wait();
        _settlingTask = Task.CompletedTask;
        _inNoFile.Clear();
        _arrived.Clear();
        _unsettled.Clear();
        _reading = null;
        Listed = false;
    }
}
