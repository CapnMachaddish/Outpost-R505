using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Server._WG.Companies;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.SideServer;
using Content.Shared.GameTicking;
using Robust.Shared.Asynchronous;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// Keeps each character's bank ledger (#1347). Every bank deposit and withdrawal is queued here and written to the
/// database in one batch every few seconds, never waited on by the game thread, and each character keeps only its
/// newest rows. A batch that fails is tried again. Callers that know what a change was for open a <see cref="Reason"/>
/// around it; anything else is a plain deposit or withdrawal. The PDA asks for the newest rows, served from memory once
/// loaded.
/// </summary>
public sealed partial class WGBankLedgerSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private WGCompanySystem _companies = default!;
    [Dependency] private WGEconomyDumpSystem _dump = default!;
    [Dependency] private WGSideServerManager _side = default!;

    /// <summary>Whether the round's money is the bank's. Any other keeps its rows for the round and stores none.</summary>
    private bool Stored => _side.Purse == WGPurse.Bank;

    /// <summary>Rows the PDA shows.</summary>
    public const int Shown = 25;

    /// <summary>Rows each character keeps in the database; older ones are deleted as new ones are written.</summary>
    public const int Kept = 200;

    /// <summary>Longest note the database holds.</summary>
    private const int MaxNote = 128;

    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RequestCooldown = TimeSpan.FromSeconds(1);

    /// <summary>How long a row waits for its character to be saved. A guest's never is.</summary>
    private static readonly TimeSpan SaveGrace = TimeSpan.FromMinutes(1);

    /// <summary>Longest the server waits at shutdown for the last rows to be written.</summary>
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(5);

    /// <summary>Rows not handed to the database yet.</summary>
    private readonly List<WGBankLedgerWrite> _queue = new();

    /// <summary>Rows the database is writing now; one batch goes out at a time.</summary>
    private readonly List<WGBankLedgerWrite> _writing = new();
    private Task _write = Task.CompletedTask;

    private readonly Dictionary<(Guid User, int Slot), List<WGBankLedgerRow>> _recent = new();

    /// <summary>Ledgers being read from the database, which are given the rows recorded meanwhile.</summary>
    private readonly List<Reading> _readings = new();
    private readonly Stack<(WGBankLedgerKind Kind, string Note)> _reasons = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextRequest = new();

    /// <summary>The last character deleted from each slot. The database checks it from its own threads.</summary>
    private readonly ConcurrentDictionary<(Guid User, int Slot), Deletion> _deleted = new();
    private DateTime _lastStamp;
    private TimeSpan _nextFlush;

    /// <summary>A character's ledger while it is read: its rows that may not be stored yet.</summary>
    private sealed class Reading((Guid User, int Slot) character, List<WGBankLedgerRow> rows)
    {
        public readonly (Guid User, int Slot) Character = character;
        public readonly List<WGBankLedgerRow> Rows = rows;
    }

    /// <summary>A deleted character's rows, set aside in case the deletion fails. Rows up to its time were theirs.</summary>
    private sealed class Deletion(DateTime time)
    {
        public readonly DateTime Time = time;
        public readonly List<WGBankLedgerWrite> Held = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGBankLedgerRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGBankLedgerAdminRequestEvent>(OnAdminRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            Flush();
            _recent.Clear();
            _nextRequest.Clear();
        });
    }

    public override void Shutdown()
    {
        base.Shutdown();
        try
        {
            _tasks.BlockWaitOnTask(Task.WhenAny(FlushAsync(), Task.Delay(ShutdownWait)));
        }
        catch (Exception e)
        {
            Log.Error($"Could not write the last bank ledger rows at shutdown: {e}");
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextFlush)
            return;

        _nextFlush = _timing.CurTime + FlushInterval;
        Flush();
    }

    /// <summary>Labels the bank changes made until the scope is disposed, such as a ship purchase and the ship's name.</summary>
    public ReasonScope Reason(WGBankLedgerKind kind, string note = "")
    {
        _reasons.Push((kind, note));
        return new ReasonScope(this);
    }

    /// <summary>The label open now, kept by a change that is recorded only after an await.</summary>
    public (WGBankLedgerKind Kind, string Note)? CurrentReason()
    {
        return _reasons.TryPeek(out var reason) ? reason : null;
    }

    /// <summary>
    /// The time of a new row: in microseconds, as Postgres stores it, and later than any before it. So it orders a
    /// character's rows and tells one from another.
    /// </summary>
    public DateTime Stamp()
    {
        var now = DateTime.UtcNow;
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        _lastStamp = now > _lastStamp ? now : _lastStamp.AddTicks(TimeSpan.TicksPerMicrosecond);
        return _lastStamp;
    }

    /// <summary>
    /// Queues a change to the bank account of the character in a player's slot, under the given label, else the one
    /// open now, else a plain deposit or withdrawal. A change recorded after the fact gives the <see cref="Stamp"/>
    /// taken when it was made.
    /// </summary>
    public void Record(Guid user, int slot, long amount, long balanceAfter, (WGBankLedgerKind Kind, string Note)? label = null,
        DateTime? time = null)
    {
        if (amount == 0)
            return;

        var (kind, note) = label ?? CurrentReason()
            ?? (amount > 0 ? WGBankLedgerKind.Deposit : WGBankLedgerKind.Withdrawal, string.Empty);
        var write = new WGBankLedgerWrite(user, slot, time ?? Stamp(), kind, amount, balanceAfter, Storable(note));
        _dump.Personal(write);
        if (!Stored)
        {
            _recent[(user, slot)] = Newest((_recent.GetValueOrDefault((user, slot)) ?? new()).Append(Row(write)), Shown);
            return;
        }

        if (DeletionOf(write) is { } deletion)
        {
            deletion.Held.Add(write);
            return;
        }

        _queue.Add(write);
        var key = (user, slot);
        foreach (var reading in _readings)
        {
            if (reading.Character == key)
                reading.Rows.Add(Row(write));
        }

        if (_recent.TryGetValue(key, out var recent))
            _recent[key] = Newest(recent.Append(Row(write)), Shown);
    }

    /// <summary>
    /// Sets aside the rows held for a character being deleted, so a new one in its slot neither shows nor gets them.
    /// Returns what puts them back if the deletion fails.
    /// </summary>
    public Action Forget(Guid user, int slot)
    {
        var key = (user, slot);
        var deletion = new Deletion(Stamp());
        _deleted.TryGetValue(key, out var earlier);
        _deleted[key] = deletion;
        deletion.Held.AddRange(_queue.Where(w => w.UserId == user && w.Slot == slot));
        _queue.RemoveAll(w => w.UserId == user && w.Slot == slot);
        _recent.Remove(key);

        return () =>
        {
            var undone = earlier == null
                ? _deleted.TryRemove(new KeyValuePair<(Guid User, int Slot), Deletion>(key, deletion))
                : _deleted.TryUpdate(key, earlier, deletion);
            if (!undone)
                return;

            _queue.InsertRange(0, deletion.Held);
            _recent.Remove(key);
        };
    }

    /// <summary>Drops a character's newest rows from memory after some were stored past this system.</summary>
    public void ReadAgain(Guid user, int slot) => _recent.Remove((user, slot));

    /// <summary>The deletion that took a row's character, if one did.</summary>
    private Deletion? DeletionOf(WGBankLedgerWrite write)
    {
        return _deleted.TryGetValue((write.UserId, write.Slot), out var deletion) && write.Time <= deletion.Time
            ? deletion
            : null;
    }

    private bool IsDeleted(WGBankLedgerWrite write) => DeletionOf(write) != null;

    /// <summary>Starts writing everything queued in one batch, unless the last one is still being written.</summary>
    public void Flush()
    {
        if (_queue.Count > 0 && _write.IsCompleted)
            _write = WriteAsync();
    }

    /// <summary>Waits for the batch being written, then writes everything queued, for tests and shutdown.</summary>
    public async Task FlushAsync()
    {
        while (!_write.IsCompleted)
            await _write;

        Flush();
        await _write;
    }

    /// <summary>Writes the queue. Never throws: rows that couldn't be written go back to wait for the next batch.</summary>
    private async Task WriteAsync()
    {
        _writing.AddRange(_queue);
        _queue.Clear();
        List<WGBankLedgerWrite> back;
        try
        {
            var unsaved = await _db.AddBankLedgerAsync(_writing.ToList(), Kept, IsDeleted);
            var now = DateTime.UtcNow;
            back = unsaved.Where(w => IsDeleted(w) || now - w.Time < SaveGrace).ToList();
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write {_writing.Count} bank ledger rows, which will be tried again: {e}");
            back = _writing.Select(w => w with { Retried = true }).ToList();
        }

        _writing.Clear();
        foreach (var write in back)
            DeletionOf(write)?.Held.Add(write);
        _queue.InsertRange(0, back.Where(w => !IsDeleted(w)));
    }

    private void OnRequest(WGBankLedgerRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_nextRequest.TryGetValue(session.UserId, out var next) && _timing.RealTime < next)
            return;

        _nextRequest[session.UserId] = _timing.RealTime + RequestCooldown;
        _ = SendLedger(session);
    }

    /// <summary>The played character's newest rows, loading them from the database the first time.</summary>
    public async Task<List<WGBankLedgerRow>?> GetRecent(ICommonSession session)
    {
        if (_companies.PlayedSlot(session) is not { } slot)
            return null;

        var key = (session.UserId.UserId, slot);
        if (_recent.TryGetValue(key, out var rows))
            return rows;

        if (!Stored)
            return new List<WGBankLedgerRow>();

        try
        {
            rows = await ReadAsync(key, Shown);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the bank ledger of {session.Name}: {e}");
            return null;
        }

        _recent[key] = rows;
        return rows;
    }

    /// <summary>
    /// A character's newest rows: the stored ones, and those still on their way there. A row can be both by the time the
    /// database answers, and is listed once.
    /// </summary>
    private async Task<List<WGBankLedgerRow>> ReadAsync((Guid User, int Slot) key, int count)
    {
        var reading = new Reading(key, _writing.Concat(_queue)
            .Where(w => w.UserId == key.User && w.Slot == key.Slot)
            .Select(Row)
            .ToList());
        _readings.Add(reading);
        List<WolfgateBankLedger> stored;
        try
        {
            stored = await _db.GetBankLedgerAsync(key.User, key.Slot, count);
        }
        finally
        {
            _readings.Remove(reading);
        }

        var rows = reading.Rows.Concat(stored.Select(s =>
            new WGBankLedgerRow(s.Time, (WGBankLedgerKind) s.Kind, s.Amount, s.BalanceAfter, s.Note)));
        if (_deleted.TryGetValue(key, out var deletion))
            rows = rows.Where(r => r.Time > deletion.Time);
        return Newest(rows, count);
    }

    private async Task SendLedger(ICommonSession session)
    {
        if (await GetRecent(session) is not { } rows || session.Status == SessionStatus.Disconnected)
            return;

        RaiseNetworkEvent(new WGBankLedgerEvent(rows.ToList(), _companies.LedgerFor(session)), session.Channel);
    }

    private static WGBankLedgerRow Row(WGBankLedgerWrite write)
    {
        return new WGBankLedgerRow(write.Time, write.Kind, write.Amount, write.BalanceAfter, write.Note);
    }

    private static List<WGBankLedgerRow> Newest(IEnumerable<WGBankLedgerRow> rows, int count)
    {
        return rows.DistinctBy(r => r.Time).OrderByDescending(r => r.Time).Take(count).ToList();
    }

    /// <summary>
    /// A note cut to what the column holds, without what Postgres refuses in text: one such row would fail its batch
    /// every time.
    /// </summary>
    private static string Storable(string note)
    {
        var builder = new StringBuilder();
        foreach (var rune in note.EnumerateRunes())
        {
            if (rune.Value == 0)
                continue;

            if (builder.Length + rune.Utf16SequenceLength > MaxNote)
                break;

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    /// <summary>Ends a <see cref="Reason"/> when disposed.</summary>
    public readonly struct ReasonScope(WGBankLedgerSystem ledger) : IDisposable
    {
        public void Dispose()
        {
            ledger._reasons.TryPop(out _);
        }
    }
}
