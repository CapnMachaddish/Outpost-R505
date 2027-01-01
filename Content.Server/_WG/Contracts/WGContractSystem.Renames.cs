using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Standing is stored by character name: renames move it, deletes set it aside, and in-round renames are mind aliases.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>The longest name the database keeps.</summary>
    private const int StoredNameLength = 64;

    /// <summary>How many times a character's rows are tried to be moved to a new name before it is left to an admin.</summary>
    private const int MoveAttempts = 3;

    /// <summary>Minds whose character was renamed or deleted after they spawned this round, and the name it goes by now.</summary>
    private readonly Dictionary<EntityUid, string> _renamed = new();

    /// <summary>The name a mind's character goes by now, following any rename made since it spawned.</summary>
    private string CurrentName(EntityUid mind, string name)
    {
        return _renamed.GetValueOrDefault(mind) ?? name;
    }

    /// <summary>A holder under the character's current name.</summary>
    private WGContractHolder Current(WGContractHolder holder)
    {
        return _mind.TryGetMind(holder.User, out var mind) && mind.Value.Comp.CharacterName == holder.Character
                                                           && _renamed.TryGetValue(mind.Value.Owner, out var now)
            ? new WGContractHolder(holder.User, now)
            : holder;
    }

    /// <summary>A slot was saved: a rename moves its record, or joins another slot's and sets its own aside.</summary>
    /// <returns>An undo for a failed profile save, or null.</returns>
    public Action? ProfileSaved(NetUserId user, int slot, IReadOnlyDictionary<int, ICharacterProfile> before, ICharacterProfile after)
    {
        // Called from the profile save itself, which must go ahead whatever happens to the contract record.
        try
        {
            return Guarded(MoveRecord(user, slot, before, after));
        }
        catch (Exception e)
        {
            Log.Error($"Could not move the contract record of {user}'s slot {slot}: {e}");
            return null;
        }
    }

    private Action? MoveRecord(NetUserId user, int slot, IReadOnlyDictionary<int, ICharacterProfile> before, ICharacterProfile after)
    {
        if (before.GetValueOrDefault(slot) is not HumanoidCharacterProfile old || after is not HumanoidCharacterProfile now
            || old.Name == now.Name || string.IsNullOrWhiteSpace(old.Name) || string.IsNullOrWhiteSpace(now.Name)
            || before.Any(p => p.Key != slot && p.Value is HumanoidCharacterProfile other && other.Name == old.Name))
            return null;

        var taken = before.Any(p => p.Key != slot && p.Value is HumanoidCharacterProfile other && other.Name == now.Name);
        var to = taken ? SetAsideName(old.Name) : now.Name;
        // Joining another slot's record: the old rows are set aside, but the body in the round goes on as the new name.
        var followed = RenameCharacter(new WGContractHolder(user, old.Name), to, now.Name);

        return () =>
        {
            Log.Warning($"The profile of {user} failed to save as {now.Name}; their contract record goes back to {old.Name}");
            RenameCharacter(new WGContractHolder(user, to), old.Name, undo: true);
            if (!taken)
                return;

            // The body followed the other slot's name rather than the set-aside one: bring it and its work back too.
            if (_mind.TryGetMind(user, out var mind) && _renamed.GetValueOrDefault(mind.Value.Owner) == now.Name)
                _renamed[mind.Value.Owner] = old.Name;
            if (followed != null)
                Unfollow(followed, new WGContractHolder(user, now.Name), new WGContractHolder(user, old.Name));
            var back = new WGContractHolderRenamedEvent(new WGContractHolder(user, now.Name), new WGContractHolder(user, old.Name));
            RaiseLocalEvent(ref back);
        };
    }

    /// <summary>A slot was deleted: its record is set aside under a marked name.</summary>
    /// <returns>An undo for a failed deletion, or null.</returns>
    public Action? CharacterDeleted(NetUserId user, int slot, IReadOnlyDictionary<int, ICharacterProfile> before)
    {
        // Called from the deletion itself, which must go ahead whatever happens to the contract record.
        try
        {
            return Guarded(SetRecordAside(user, slot, before));
        }
        catch (Exception e)
        {
            Log.Error($"Could not set aside the contract record of {user}'s slot {slot}: {e}");
            return null;
        }
    }

    /// <summary>An undo the caller runs inside its own catch, so a failure in it can't hide the error being handled.</summary>
    private Action? Guarded(Action? undo)
    {
        if (undo == null)
            return null;

        return () =>
        {
            try
            {
                undo();
            }
            catch (Exception e)
            {
                Log.Error($"Could not move a contract record back after a failed save: {e}");
            }
        };
    }

    private Action? SetRecordAside(NetUserId user, int slot, IReadOnlyDictionary<int, ICharacterProfile> before)
    {
        if (before.GetValueOrDefault(slot) is not HumanoidCharacterProfile gone || string.IsNullOrWhiteSpace(gone.Name)
            || before.Any(p => p.Key != slot && p.Value is HumanoidCharacterProfile other && other.Name == gone.Name))
            return null;

        var aside = SetAsideName(gone.Name);
        RenameCharacter(new WGContractHolder(user, gone.Name), aside);
        return () =>
        {
            Log.Warning($"The deletion of {gone.Name} ({user}) failed to save; their contract record goes back to the name");
            RenameCharacter(new WGContractHolder(user, aside), gone.Name, undo: true);
        };
    }

    /// <summary>Starts the mark on a set-aside record's name.</summary>
    private const string SetAsideMark = " (deleted ";

    /// <summary>The marked key a deleted character's record is kept under; <see cref="ShownName"/> strips it.</summary>
    public static string SetAsideName(string name)
    {
        var mark = $"{SetAsideMark}{DateTime.UtcNow:yyyy-MM-dd} {Guid.NewGuid().ToString()[..4]})";
        return name[..Math.Min(name.Length, StoredNameLength - mark.Length)] + mark;
    }

    /// <summary>A character's name as other players see it, without the mark a set-aside record is stored under.</summary>
    public static string ShownName(string character)
    {
        // Synths and IPCs may name themselves with brackets, so only a whole mark at the end is taken off.
        var mark = character.LastIndexOf(SetAsideMark, StringComparison.Ordinal);
        return mark > 0 && character.EndsWith(')') && character.Length - mark == SetAsideMarkLength ? character[..mark] : character;
    }

    /// <summary>The length of the whole mark: " (deleted yyyy-MM-dd tag)".</summary>
    private const int SetAsideMarkLength = 26;

    /// <summary>Moves a record to a new name; the body goes on as <paramref name="follow"/>. An <paramref name="undo"/> moves only rows still under <paramref name="from"/>.</summary>
    /// <returns>What the body carried over, when <paramref name="follow"/> isn't the new name.</returns>
    public FollowedWork? RenameCharacter(WGContractHolder from, string to, string? follow = null, bool undo = false)
    {
        if (from.Character == to)
            return null;

        follow ??= to;
        var target = new WGContractHolder(from.User, to);
        // Only the body in the round as this character follows it; a later one of the old name is someone new.
        if (_mind.TryGetMind(from.User, out var mind) && mind.Value.Comp.CharacterName is { } spawned
                                                      && CurrentName(mind.Value.Owner, spawned) == from.Character)
            _renamed[mind.Value.Owner] = follow;

        var reload = Rekey(from, target);
        var followed = follow != to ? Follow(target, new WGContractHolder(from.User, follow)) : null;
        var renamed = new WGContractHolderRenamedEvent(from, new WGContractHolder(from.User, follow));
        RaiseLocalEvent(ref renamed);
        var generation = _generation;

        // After any save already queued for the old name, so it lands before the rows move.
        var previous = _saves;
        _saves = Move();
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{from.Character} ({from.User}) is now {to}: their contract standing and stories follow");

        async Task Move()
        {
            await AfterSaves(previous);
            // One transaction, retried only while rows remain under the old name.
            for (var attempt = 0; attempt < MoveAttempts; attempt++)
            {
                try
                {
                    var moved = await _db.RenameContractCharacterAsync(from.User.UserId, from.Character, to, undo || attempt > 0);
                    if (moved > 0)
                        Log.Info($"Moved {moved} contract rows of {from.User} from {from.Character} to {to}");
                    break;
                }
                catch (Exception e)
                {
                    if (attempt == MoveAttempts - 1)
                        Log.Error($"Could not move contract standing of {from.User} from {from.Character} to {to}: {e}");
                    else
                        await Task.Delay(TimeSpan.FromSeconds(2 << attempt));
                }
            }

            // A read of either name was under way and has been dropped: read the moved rows instead, in the same round.
            if (reload && generation == _generation)
                EnsureLoaded(target);
        }

        return followed;
    }

    /// <summary>Moves this round's memory to the new name. Returns whether a read was under way, to redo it.</summary>
    private bool Rekey(WGContractHolder from, WGContractHolder to)
    {
        MoveKey(_standing, from, to);
        MoveKey(_favours, from, to);
        MoveKey(_peaks, from, to);
        MoveKey(_stories, from, to);
        MoveKey(_history, from, to);
        if (_owed.Remove(from, out var owed))
            _owed[to] = _owed.GetValueOrDefault(to) + owed;
        if (_owedItems.Remove(from, out var items))
            _owedItems.GetOrNew(to).AddRange(items);
        MoveKey(_unmended, from, to);

        foreach (var set in new[] { _loaded, _storiesLoaded })
        {
            set.Remove(to);
            if (set.Remove(from))
                set.Add(to);
        }

        // What is paid once a shift stays paid under either name.
        foreach (var set in new[] { _retainersPaid, _shortHandedHelped, _newcomersPaid })
        {
            if (set.Remove(from))
                set.Add(to);
        }

        var reload = _loading.Remove(from) | _storiesLoading.Remove(from) | _loading.Remove(to) | _storiesLoading.Remove(to);
        MovePairs(_ledger, from, to);
        MovePairs(_streaks, from, to);
        MovePairs(_callIns, from, to);
        MovePairs(_chapterRetry, from, to);
        foreach (var story in _sectorStories.Values.Concat(_sectorFinished.Values))
        {
            if (story.Participants.Remove(from))
                story.Participants.Add(to);
        }

        foreach (var contract in _contracts.Values)
        {
            if (contract.User == from.User && contract.Character == from.Character)
                contract.Character = to.Character;
            if (contract.ReservedFor == from.User && contract.ReservedCharacter == from.Character)
                contract.ReservedCharacter = to.Character;
            if (contract.HeldFor == from)
                contract.HeldFor = to;
        }

        // A chit left on a station in stasis follows its holder too.
        var chits = AllEntityQuery<WGContractChitComponent>();
        while (chits.MoveNext(out _, out var chit))
        {
            if (chit.Holder == from)
                chit.Holder = to;
        }

        _dirty = true;
        return reload;
    }

    /// <summary>Moves the body's contracts and owed pay from a set-aside name to the name it goes on as.</summary>
    private FollowedWork Follow(WGContractHolder setAside, WGContractHolder body)
    {
        var work = new FollowedWork();
        // What is paid once a shift stays paid for the body, or a rename onto another slot's name would pay it again.
        foreach (var set in new[] { _retainersPaid, _shortHandedHelped, _newcomersPaid })
        {
            if (set.Contains(setAside))
                set.Add(body);
        }

        if (_owed.Remove(setAside, out var owed))
        {
            _owed[body] = _owed.GetValueOrDefault(body) + owed;
            work.Owed = owed;
        }

        if (_owedItems.Remove(setAside, out var items))
        {
            _owedItems.GetOrNew(body).AddRange(items);
            work.Items.AddRange(items);
        }

        foreach (var contract in _contracts.Values)
        {
            if (contract.User == setAside.User && contract.Character == setAside.Character)
            {
                contract.Character = body.Character;
                work.Held.Add(contract);
            }

            if (contract.ReservedFor == setAside.User && contract.ReservedCharacter == setAside.Character)
            {
                contract.ReservedCharacter = body.Character;
                work.Reserved.Add(contract);
            }

            if (contract.HeldFor == setAside)
            {
                contract.HeldFor = body;
                work.Favoured.Add(contract);
            }
        }

        EnsureLoaded(body);
        _dirty = true;
        return work;
    }

    /// <summary>Undoes <see cref="Follow"/>, returning only what it moved.</summary>
    private void Unfollow(FollowedWork work, WGContractHolder body, WGContractHolder back)
    {
        if (work.Owed > 0 && _owed.TryGetValue(body, out var owed))
        {
            var moved = Math.Min(owed, work.Owed);
            if (owed - moved > 0)
                _owed[body] = owed - moved;
            else
                _owed.Remove(body);
            _owed[back] = _owed.GetValueOrDefault(back) + moved;
        }

        if (work.Items.Count > 0 && _owedItems.TryGetValue(body, out var items))
        {
            foreach (var item in work.Items)
            {
                if (items.Remove(item))
                    _owedItems.GetOrNew(back).Add(item);
            }

            if (items.Count == 0)
                _owedItems.Remove(body);
        }

        foreach (var contract in work.Held.Where(c => c.User == body.User && c.Character == body.Character))
        {
            contract.Character = back.Character;
        }

        foreach (var contract in work.Reserved.Where(c => c.ReservedFor == body.User && c.ReservedCharacter == body.Character))
        {
            contract.ReservedCharacter = back.Character;
        }

        foreach (var contract in work.Favoured.Where(c => c.HeldFor == body))
        {
            contract.HeldFor = back;
        }

        _dirty = true;
    }

    /// <summary>What a body carried over to the name it went on as when its character joined another slot's record.</summary>
    public sealed class FollowedWork
    {
        public int Owed;
        public readonly List<WGContractCallInItem> Items = new();
        public readonly List<WGContract> Held = new();
        public readonly List<WGContract> Reserved = new();
        public readonly List<WGContract> Favoured = new();
    }

    /// <summary>Puts what was held for one name under another, in place of what that one held.</summary>
    private static void MoveKey<T>(Dictionary<WGContractHolder, T> map, WGContractHolder from, WGContractHolder to)
    {
        map.Remove(to);
        if (map.Remove(from, out var value))
            map[to] = value;
    }

    private static void MovePairs<T>(Dictionary<(WGContractHolder, string), T> map, WGContractHolder from, WGContractHolder to)
    {
        foreach (var key in map.Keys.Where(k => k.Item1 == to).ToList())
        {
            map.Remove(key);
        }

        foreach (var key in map.Keys.Where(k => k.Item1 == from).ToList())
        {
            if (map.Remove(key, out var value))
                map[(to, key.Item2)] = value;
        }
    }
}

/// <summary>Raised when a character's body goes on under another name, so work other systems keep by holder follows it.</summary>
[ByRefEvent]
public readonly record struct WGContractHolderRenamedEvent(WGContractHolder From, WGContractHolder To);
