using System.Diagnostics.CodeAnalysis;
using Content.Shared.NPC;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>A hostile some member of a squad or hive has seen.</summary>
[Virtual]
public class MobGroupHostile
{
    /// <summary>Where a member last saw it.</summary>
    public EntityCoordinates Position = EntityCoordinates.Invalid;

    /// <summary>When a member last saw it.</summary>
    public TimeSpan SeenAt;

    /// <summary>Takes in what a member sees of the hostile now.</summary>
    public virtual void Seen(MobKnownHostile entry, TimeSpan now)
    {
        Position = entry.Position;
        SeenAt = now;
    }
}

/// <summary>One squad or hive: mobs of one group (<see cref="MobGroupKey"/>) a group system runs together.</summary>
public abstract class MobGroupState
{
    /// <summary>The group's id, never 0.</summary>
    public int Id;

    /// <summary>The group every member belongs to.</summary>
    public MobGroupKey Key;

    /// <summary>The live members.</summary>
    public readonly List<EntityUid> Members = new();

    /// <summary>The most members the group has had.</summary>
    public int Start;

    /// <summary>Whether any member is awake (<see cref="ActiveNPCComponent"/>).</summary>
    public bool AnyAwake(IEntityManager entMan)
    {
        foreach (var member in Members)
        {
            if (entMan.HasComponent<ActiveNPCComponent>(member))
                return true;
        }

        return false;
    }
}

/// <summary>A <see cref="MobGroupState"/> with the hostiles its members have seen, shared between them.</summary>
public abstract class MobGroupState<THostile> : MobGroupState where THostile : MobGroupHostile, new()
{
    /// <summary>Hostiles a member has seen.</summary>
    public readonly Dictionary<EntityUid, THostile> Known = new();

    /// <summary>Adds the hostiles a member sees this pass to the shared memory.</summary>
    public void Remember(List<MobKnownHostile> entries, TimeSpan now, IEntityManager entMan)
    {
        foreach (var entry in entries)
        {
            if (!entry.Visible || !entry.Position.IsValid(entMan))
                continue;

            if (!Known.TryGetValue(entry.Uid, out var known))
            {
                known = new THostile();
                Known[entry.Uid] = known;
            }

            known.Seen(entry, now);
        }
    }

    /// <summary>Lists the hostiles no member has seen within the memory, or that no longer fight.</summary>
    public void CollectStale(TimeSpan now, TimeSpan memory, MobSensesSystem senses, List<EntityUid> into)
    {
        into.Clear();
        foreach (var (hostile, known) in Known)
        {
            if (now - known.SeenAt > memory || !senses.IsFighting(hostile))
                into.Add(hostile);
        }
    }
}

/// <summary>
/// The groups of one kind, squads or hives, by id, with the mobs waiting to be placed in one on the next update.
/// </summary>
public sealed class MobGroupRoster<TGroup> where TGroup : MobGroupState, new()
{
    public readonly Dictionary<int, TGroup> Groups = new();

    /// <summary>Mobs to place in a group on the next update.</summary>
    public readonly HashSet<EntityUid> Joining = new();

    /// <summary>A group of each key, the first made while it lasts.</summary>
    private readonly Dictionary<MobGroupKey, TGroup> _byKey = new();

    private readonly List<EntityUid> _taken = new();
    private readonly List<int> _empty = new();
    private int _nextId;

    /// <summary>Gets a group by id. Id 0 is no group.</summary>
    public bool TryGet(int id, [NotNullWhen(true)] out TGroup? group)
    {
        group = null;
        return id != 0 && Groups.TryGetValue(id, out group);
    }

    /// <summary>Gets a group of the key.</summary>
    public bool TryGetByKey(MobGroupKey key, [NotNullWhen(true)] out TGroup? group)
    {
        return _byKey.TryGetValue(key, out group);
    }

    /// <summary>Starts an empty group of the key.</summary>
    public TGroup Create(MobGroupKey key)
    {
        var group = new TGroup { Id = ++_nextId, Key = key };
        Groups[group.Id] = group;
        _byKey.TryAdd(key, group);
        return group;
    }

    /// <summary>Drops the group with the id, handing its key's index to another group of the key if there is one.</summary>
    private void Drop(int id)
    {
        if (!Groups.Remove(id, out var group)
            || !_byKey.TryGetValue(group.Key, out var indexed)
            || indexed != group)
            return;

        _byKey.Remove(group.Key);
        foreach (var other in Groups.Values)
        {
            if (other.Key != group.Key)
                continue;

            _byKey[group.Key] = other;
            break;
        }
    }

    /// <summary>Adds the mob to the group and keeps its peak size.</summary>
    public static void Add(TGroup group, EntityUid uid)
    {
        group.Members.Add(uid);
        group.Start = Math.Max(group.Start, group.Members.Count);
    }

    /// <summary>Takes the mob out of the group with the id, dropping the group once empty.</summary>
    public void Remove(int id, EntityUid uid)
    {
        if (!TryGet(id, out var group))
            return;

        group.Members.Remove(uid);
        if (group.Members.Count == 0)
            Drop(id);
    }

    /// <summary>Takes the waiting mobs and clears the wait list, so placing them may queue others for next time.</summary>
    public List<EntityUid> TakeJoining()
    {
        _taken.Clear();
        _taken.AddRange(Joining);
        Joining.Clear();
        return _taken;
    }

    /// <summary>Marks a group to drop at <see cref="DropEmpty"/>, as one left empty during an update pass.</summary>
    public void MarkEmpty(TGroup group)
    {
        _empty.Add(group.Id);
    }

    /// <summary>Drops the groups marked empty.</summary>
    public void DropEmpty()
    {
        foreach (var id in _empty)
        {
            Drop(id);
        }

        _empty.Clear();
    }

    public void Clear()
    {
        Groups.Clear();
        _byKey.Clear();
        Joining.Clear();
        _empty.Clear();
    }
}

/// <summary>Group-wide settings combined from every member's own component, as a squad's or a hive's.</summary>
public interface IMobGroupSettings<in TComp> where TComp : IComponent
{
    /// <summary>Takes in one member's settings.</summary>
    void Fold(TComp member);

    /// <summary>Turns the sums into means over the members.</summary>
    void Finish(int count);
}

public static class MobGroupSettings
{
    /// <summary>Folds every member's <typeparamref name="TComp"/> into the seed and finishes it.</summary>
    public static TSettings Combine<TComp, TSettings>(IEntityManager entMan, List<EntityUid> members, TSettings seed)
        where TComp : IComponent
        where TSettings : struct, IMobGroupSettings<TComp>
    {
        foreach (var member in members)
        {
            if (entMan.TryGetComponent(member, out TComp? comp))
                seed.Fold(comp);
        }

        seed.Finish(Math.Max(1, members.Count));
        return seed;
    }
}
