using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Companies;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking.Events;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Events;
using Content.Shared._WG.FactionLock;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.FactionLock;

/// <summary>
/// Persists a character's locked faction on first non-civilian spawn and blocks switching to other non-civilian factions.
/// </summary>
public sealed partial class WGFactionLockSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private UserDbDataManager _userDb = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private ISawmill _log = default!;

    /// <summary>Locked faction id by character slot, per online player.</summary>
    private readonly Dictionary<NetUserId, Dictionary<int, string>> _locks = new();

    /// <summary>Each player's load, spawn writes and admin changes, chained so they apply in order.</summary>
    private readonly Dictionary<NetUserId, Task> _queues = new();

    /// <summary>Bumped when a slot's character is deleted or an admin sets its lock, so older queued spawn writes are dropped.</summary>
    private readonly Dictionary<(NetUserId User, int Slot), int> _versions = new();

    /// <summary>Spawn locks whose save failed, kept so a reconnect doesn't drop them and a later spawn saves them again.</summary>
    private readonly Dictionary<(NetUserId User, int Slot), string> _unsaved = new();

    private const int PersistAttempts = 3;
    private static readonly TimeSpan PersistRetryDelay = TimeSpan.FromSeconds(5);

    private readonly List<Task> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        _log = Logger.GetSawmill("wg.factionlock");
        _players.PlayerStatusChanged += OnPlayerStatus;
        _admins.OnPermsChanged += OnPermsChanged;
        // Joining waits for user data, so no job is checked against locks that haven't loaded; a failed load kicks the player.
        _userDb.AddOnLoadPlayer(LoadPlayer);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawned);
        SubscribeLocalEvent<IsJobAllowedEvent>(OnIsJobAllowed);
        SubscribeLocalEvent<StationJobsGetCandidatesEvent>(OnStationJobsGetCandidates);
        SubscribeLocalEvent<GetDisallowedJobsEvent>(OnGetDisallowedJobs);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatus;
        _admins.OnPermsChanged -= OnPermsChanged;
    }

    /// <summary>Waits for all in-flight database loads and writes; for tests and admin commands.</summary>
    public async Task Flush()
    {
        while (_pending.Count > 0)
        {
            var batch = _pending.ToArray();
            await Task.WhenAll(batch);
            _pending.RemoveAll(t => batch.Contains(t));
        }
    }

    /// <summary>Returns the locked faction id for an online player's character slot, or null if unlocked.</summary>
    public string? GetLock(NetUserId user, int slot) =>
        _locks.TryGetValue(user, out var bySlot) && bySlot.TryGetValue(slot, out var faction) ? faction : null;

    /// <summary>Returns whether a session's currently selected character is allowed to take <paramref name="jobId"/>.</summary>
    public bool IsJobAllowed(NetUserId user, string jobId)
    {
        if (jobId is "Godfather" or "Fugitive")
            return false;
        if (!_prototypes.TryIndex<JobPrototype>(jobId, out var job))
            return true;
        if (_preferences.GetPreferencesOrNull(user) is not { } prefs)
            return true;
        var locked = GetLock(user, prefs.SelectedCharacterIndex);
        return WGFactionLockPolicy.IsAllowed(locked, job);
    }

    /// <summary>Whether some job locks characters to <paramref name="faction"/>, so a lock to it can be honoured.</summary>
    public bool IsLockableFaction(string faction) => WGFactionLockPolicy.LockableFactions(_prototypes).Contains(faction);

    /// <summary>
    /// Admin override: sets a character slot's faction lock, or clears it when <paramref name="faction"/> is null,
    /// and refreshes the online client. Returns null when the slot holds no character. It checks and logs nothing; what
    /// staff do goes through <see cref="ChangeLockAsync"/>.
    /// </summary>
    public async Task<WGStoredCharacterFaction?> SetLockAsync(NetUserId user, int slot, string? faction)
    {
        var (_, before) = await StoreLockAsync(user, slot, faction, _ => WGFactionLockOutcome.Done);
        ReloadPanels(user);
        return before == null ? null : before with { Faction = faction };
    }

    /// <summary>
    /// Stores a lock after the player's earlier lock work if <paramref name="check"/> says Done about the character as it
    /// is right before. Returns that character, or null when the slot holds none.
    /// </summary>
    private Task<(WGFactionLockOutcome Outcome, WGStoredCharacterFaction? Before)> StoreLockAsync(NetUserId user, int slot,
        string? faction, Func<WGStoredCharacterFaction, WGFactionLockOutcome> check) =>
        Serialize<(WGFactionLockOutcome, WGStoredCharacterFaction?)>(user, async () =>
        {
            if (_side.IsSide)
                return (WGFactionLockOutcome.NoRights, null);

            var entry = (await ReadLocksAsync(user)).FirstOrDefault(d => d.Slot == slot);
            if (entry == null)
                return (WGFactionLockOutcome.NoCharacter, null);
            var outcome = check(entry);
            if (outcome != WGFactionLockOutcome.Done)
                return (outcome, entry);
            await _db.SetCharacterFactionLockAsync(entry.ProfileId, faction);
            Bump(user, slot);
            if (_locks.TryGetValue(user, out var bySlot))
            {
                if (faction == null)
                    bySlot.Remove(slot);
                else
                    bySlot[slot] = faction;
            }
            if (_players.TryGetSessionById(user, out var session))
                SendState(session);
            return (WGFactionLockOutcome.Done, entry);
        });

    /// <summary>Drops a deleted character's cached lock and any queued spawn write, so a new character in that slot starts unlocked.</summary>
    public void ForgetSlot(NetUserId user, int slot)
    {
        Bump(user, slot);
        MarkStale(user);
        if (!_locks.TryGetValue(user, out var bySlot) || !bySlot.Remove(slot))
            return;
        if (_players.TryGetSessionById(user, out var session))
            SendState(session);
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
        {
            SendState(args.Session);
        }
        else if (args.NewStatus == SessionStatus.Disconnected)
        {
            _locks.Remove(args.Session.UserId);
            if (_queues.TryGetValue(args.Session.UserId, out var queue) && queue.IsCompleted)
                _queues.Remove(args.Session.UserId);
        }
    }

    private Task LoadPlayer(ICommonSession session, CancellationToken cancel) =>
        Serialize(session.UserId, async () =>
        {
            List<WGStoredCharacterFaction> stored = default!;
            await Retry(async () => stored = await _db.GetCharacterFactionLocksAsync(session.UserId.UserId, cancel));
            cancel.ThrowIfCancellationRequested();
            // Retire only old Underground locks, in the same queue as admin changes and spawns.
            foreach (var legacy in stored.Where(e => e.Faction == "WGUnderground" && !_side.IsSide))
                await Retry(() => _db.SetCharacterFactionLockAsync(legacy.ProfileId, null, cancel));

            var locks = stored.Where(e => e.Faction is not (null or "WGUnderground")).ToDictionary(e => e.Slot, e => e.Faction!);
            foreach (var ((_, slot), faction) in _unsaved.Where(entry => entry.Key.User == session.UserId).ToArray())
            {
                locks[slot] = faction;
                QueuePersist(session.UserId, slot, faction);
            }
            _locks[session.UserId] = locks;
            SendState(session);
        });

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent args)
    {
        // A side server honours locks and makes none.
        if (_side.IsSide || !_cfg.GetCVar(WGFactionLockCVars.Record) || args.JobId == null || !_prototypes.TryIndex<JobPrototype>(args.JobId, out var job))
            return;
        if (WGFactionLockPolicy.LockedFactionOf(job.AssignedCompany.Id) is not { } faction)
            return;
        if (_preferences.GetPreferencesOrNull(args.Player.UserId) is not { } prefs ||
            WGCompanySystem.SpawnedSlot(prefs, args.Profile) is not { } slot)
            return;

        var user = args.Player.UserId;
        if (!_locks.TryGetValue(user, out var bySlot))
            _locks[user] = bySlot = new Dictionary<int, string>();

        // A character keeps its first lock: an allied job leaves it, and a job outside it (an admin-forced spawn, or a
        // lock set while the spawn waited for its body) doesn't overwrite it. Only admins change locks.
        if (bySlot.TryGetValue(slot, out var existing))
        {
            if (_unsaved.TryGetValue((user, slot), out var unsaved))
                QueuePersist(user, slot, unsaved);
            return;
        }

        // First spawn into a locked faction permanently binds this character until an admin resets it.
        bySlot[slot] = faction;
        MarkStale(user);
        SendState(args.Player);
        QueuePersist(user, slot, faction);
        var display = WGFactionLockPolicy.DisplayName(faction, _prototypes);
        _chat.DispatchServerMessage(args.Player, Loc.GetString("wg-faction-lock-locked-chat", ("faction", display)));
    }

    /// <summary>Queues a spawn's lock to be saved after the player's earlier lock work.</summary>
    private void QueuePersist(NetUserId user, int slot, string faction)
    {
        var version = _versions.GetValueOrDefault((user, slot));
        Track(Serialize(user, () => PersistLockAsync(user, slot, faction, version)));
    }

    /// <summary>Saves a spawn's lock, unless the character was deleted or an admin set the slot since.</summary>
    private async Task PersistLockAsync(NetUserId user, int slot, string faction, int version)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Dictionary<int, int> ids = default!;
                await Retry(async () => ids = await _db.GetProfileIdsAsync(user.UserId));
                if (_versions.GetValueOrDefault((user, slot)) == version)
                {
                    // A new character's row may still be saving; retry until it exists instead of dropping the lock.
                    if (!ids.TryGetValue(slot, out var profileId))
                        throw new InvalidOperationException($"Slot {slot} of {user} has no saved character yet");
                    await Retry(() => _db.SetCharacterFactionLockAsync(profileId, faction));
                }
                _unsaved.Remove((user, slot));
                return;
            }
            catch (Exception) when (attempt < PersistAttempts)
            {
                await Task.Delay(PersistRetryDelay);
            }
            catch
            {
                if (_versions.GetValueOrDefault((user, slot)) == version)
                    _unsaved[(user, slot)] = faction;
                throw;
            }
        }
    }

    /// <summary>Marks a slot changed by an admin or a deletion, dropping older queued and unsaved spawn locks.</summary>
    private void Bump(NetUserId user, int slot)
    {
        _versions[(user, slot)] = _versions.GetValueOrDefault((user, slot)) + 1;
        _unsaved.Remove((user, slot));
    }

    /// <summary>Runs <paramref name="work"/> after the player's earlier lock work, whether that succeeded or not.</summary>
    private Task<T> Serialize<T>(NetUserId user, Func<Task<T>> work)
    {
        var next = After(_queues.GetValueOrDefault(user) ?? Task.CompletedTask, work);
        _queues[user] = next;
        return next;
    }

    private Task Serialize(NetUserId user, Func<Task> work) => Serialize(user, async () =>
    {
        await work();
        return true;
    });

    private static async Task<T> After<T>(Task previous, Func<Task<T>> work)
    {
        try
        {
            await previous;
        }
        catch
        {
            // Reported by whoever awaited the earlier work.
        }
        return await work();
    }

    /// <summary>Runs a database call, retrying while it reports the database isn't ready.</summary>
    private static async Task Retry(Func<Task> call)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await call();
                return;
            }
            catch (InvalidOperationException) when (attempt < 60)
            {
                await Task.Delay(50);
            }
        }
    }

    private void OnIsJobAllowed(ref IsJobAllowedEvent ev)
    {
        if (!IsJobAllowed(ev.Player.UserId, ev.JobId))
            ev.Cancelled = true;
    }

    private void OnStationJobsGetCandidates(ref StationJobsGetCandidatesEvent ev)
    {
        for (var i = ev.Jobs.Count - 1; i >= 0; i--)
        {
            if (!IsJobAllowed(ev.Player, ev.Jobs[i]))
                ev.Jobs.RemoveAt(i);
        }
    }

    private void OnGetDisallowedJobs(ref GetDisallowedJobsEvent ev)
    {
        if (_preferences.GetPreferencesOrNull(ev.Player.UserId) is not { } prefs)
            return;
        var locked = GetLock(ev.Player.UserId, prefs.SelectedCharacterIndex);
        if (string.IsNullOrEmpty(locked))
            return;
        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>())
        {
            if (!WGFactionLockPolicy.IsAllowed(locked, job))
                ev.Jobs.Add(job.ID);
        }
    }

    private void SendState(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame)
            return;
        var copy = _locks.TryGetValue(session.UserId, out var bySlot)
            ? new Dictionary<int, string>(bySlot)
            : new Dictionary<int, string>();
        RaiseNetworkEvent(new WGFactionLockState(copy), session.Channel);
    }

    private void Track(Task task)
    {
        _pending.RemoveAll(t => t.IsCompleted);
        _pending.Add(task.ContinueWith(done =>
        {
            if (done.Exception != null)
                _log.Error($"Faction lock task failed: {done.Exception}");
        }, TaskScheduler.Default));
    }
}
