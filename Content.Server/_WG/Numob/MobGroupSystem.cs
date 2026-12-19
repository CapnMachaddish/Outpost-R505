using Content.Shared.GameTicking;
using Content.Shared.NPC;
using Content.Shared.NPC.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// The side a mob fights for and the grid it serves. Squads, hives, packs, herds, lurkers, leaders, grenade cooldowns
/// and comms nets group by it.
/// </summary>
/// <param name="Grid">The mob's home grid, or <see cref="EntityUid.Invalid"/> off any grid.</param>
/// <param name="Name">The side: the mob's lowest faction ID, unless its family names another.</param>
public readonly record struct MobGroupKey(EntityUid Grid, string Name);

/// <summary>
/// Raised on a mob to resolve its <see cref="MobGroupKey"/>, filled with the defaults: its leash home grid (else the
/// grid it stands on) and its lowest faction ID. A family may replace either; an empty name puts it in no group.
/// </summary>
[ByRefEvent]
public record struct MobGroupKeyEvent(EntityUid Grid, string Name);

/// <summary>Raised on a tracked mob when its group key changes, so the systems that grouped it move it.</summary>
[ByRefEvent]
public readonly record struct MobGroupChangedEvent(MobGroupKey? Old, MobGroupKey? New);

/// <summary>
/// The one group registry. Resolves each mob's <see cref="MobGroupKey"/> through <see cref="MobGroupKeyEvent"/> and
/// keeps the tracked mobs (squad members, hive bodies, pack, herd and lurk members, leaders and mobs with comms) indexed
/// by it, so who counts as one's own group is asked here, never of faction friendliness, which only decides who to
/// spare and alert. An awake mob's key is re-derived about once a second, a slice of the mobs each tick, since its home
/// grid, leash or a module's answer can change with no event; a module that changes it, as on a faction change, calls
/// <see cref="Refresh"/> to re-key at once. A mob whose key changed gets <see cref="MobGroupChangedEvent"/>.
/// </summary>
public sealed partial class MobGroupSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, TrackedMob> _tracked = new();
    private readonly Dictionary<MobGroupKey, List<EntityUid>> _members = new();
    private readonly List<(EntityUid Uid, MobGroupKey? Old, MobGroupKey? New)> _changed = new();

    /// <summary>The tracked mobs of the running refresh cycle, worked through a slice per tick.</summary>
    private readonly List<EntityUid> _cycle = new();
    private int _cycleIndex;
    private TimeSpan _nextCycle;

    /// <summary>A tracked mob's last key, and how many systems track it.</summary>
    private sealed class TrackedMob
    {
        public MobGroupKey? Key;
        public int Refs;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        // These modules ask only who of their group is near, so the registry tracks their members itself.
        SubscribeLocalEvent<MobPackComponent, ComponentStartup>(OnMemberStartup);
        SubscribeLocalEvent<MobPackComponent, ComponentShutdown>(OnMemberShutdown);
        SubscribeLocalEvent<MobHerdComponent, ComponentStartup>(OnMemberStartup);
        SubscribeLocalEvent<MobHerdComponent, ComponentShutdown>(OnMemberShutdown);
        SubscribeLocalEvent<MobLurkComponent, ComponentStartup>(OnMemberStartup);
        SubscribeLocalEvent<MobLurkComponent, ComponentShutdown>(OnMemberShutdown);
        // A comms net is the caller's group, so MobCommsSystem sends to the members listed here.
        SubscribeLocalEvent<MobCommsComponent, ComponentStartup>(OnMemberStartup);
        SubscribeLocalEvent<MobCommsComponent, ComponentShutdown>(OnMemberShutdown);
    }

    private void OnMemberStartup(EntityUid uid, IComponent comp, ComponentStartup args)
    {
        Track(uid);
    }

    private void OnMemberShutdown(EntityUid uid, IComponent comp, ComponentShutdown args)
    {
        Untrack(uid);
    }

    /// <summary>The mob's group key: its tracked key, else resolved now. False for a mob in no group.</summary>
    public bool TryGetKey(EntityUid uid, out MobGroupKey key)
    {
        if (_tracked.TryGetValue(uid, out var tracked))
        {
            key = tracked.Key ?? default;
            return tracked.Key != null;
        }

        return TryResolve(uid, out key);
    }

    /// <summary>Whether both mobs resolve to the same group.</summary>
    public bool SameGroup(EntityUid a, EntityUid b)
    {
        return TryGetKey(a, out var first) && TryGetKey(b, out var second) && first == second;
    }

    /// <summary>The tracked mobs of a group.</summary>
    public IReadOnlyList<EntityUid> Members(MobGroupKey key)
    {
        return _members.TryGetValue(key, out var members) ? members : Array.Empty<EntityUid>();
    }

    /// <summary>Starts tracking the mob, or counts one more system tracking it.</summary>
    public void Track(EntityUid uid)
    {
        if (_tracked.TryGetValue(uid, out var tracked))
        {
            tracked.Refs++;
            return;
        }

        tracked = new TrackedMob { Refs = 1 };
        if (TryResolve(uid, out var key))
            tracked.Key = key;

        _tracked[uid] = tracked;
        Index(uid, tracked.Key);
    }

    /// <summary>Stops one system's tracking of the mob, dropping it from its group once none track it.</summary>
    public void Untrack(EntityUid uid)
    {
        if (!_tracked.TryGetValue(uid, out var tracked) || --tracked.Refs > 0)
            return;

        _tracked.Remove(uid);
        Unindex(uid, tracked.Key);
    }

    /// <summary>Re-derives a slice of the awake tracked mobs' keys, so each is refreshed about once a second.</summary>
    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (_cycleIndex >= _cycle.Count)
        {
            if (now < _nextCycle)
                return;

            _nextCycle = now + RefreshInterval;
            _cycle.Clear();
            _cycle.AddRange(_tracked.Keys);
            _cycleIndex = 0;
        }

        var slice = Math.Max(1, (int) MathF.Ceiling(_cycle.Count * frameTime / (float) RefreshInterval.TotalSeconds));
        var end = Math.Min(_cycle.Count, _cycleIndex + slice);
        _changed.Clear();
        for (; _cycleIndex < end; _cycleIndex++)
        {
            var uid = _cycle[_cycleIndex];
            // An asleep mob keeps its key until it wakes.
            if (_tracked.TryGetValue(uid, out var tracked) && HasComp<ActiveNPCComponent>(uid))
                Rederive(uid, tracked);
        }

        RaiseChanged();
    }

    /// <summary>Re-derives a tracked mob's key now, for a module that has just changed what its key is made of.</summary>
    public void Refresh(EntityUid uid)
    {
        if (!_tracked.TryGetValue(uid, out var tracked))
            return;

        _changed.Clear();
        Rederive(uid, tracked);
        RaiseChanged();
    }

    private void Rederive(EntityUid uid, TrackedMob tracked)
    {
        MobGroupKey? key = TryResolve(uid, out var resolved) ? resolved : null;
        if (key == tracked.Key)
            return;

        _changed.Add((uid, tracked.Key, key));
        Unindex(uid, tracked.Key);
        tracked.Key = key;
        Index(uid, key);
    }

    /// <summary>Raised after the keys are moved: a handler may track or untrack mobs, or refresh one.</summary>
    private void RaiseChanged()
    {
        if (_changed.Count == 0)
            return;

        // Copied, so a handler's own Refresh doesn't clear the list under this loop. Changes are rare.
        var changed = _changed.ToArray();
        _changed.Clear();
        foreach (var (uid, old, key) in changed)
        {
            var ev = new MobGroupChangedEvent(old, key);
            RaiseLocalEvent(uid, ref ev);
        }
    }

    private bool TryResolve(EntityUid uid, out MobGroupKey key)
    {
        key = default;
        if (TerminatingOrDeleted(uid))
            return false;

        var name = string.Empty;
        if (TryComp<NpcFactionMemberComponent>(uid, out var member))
        {
            foreach (var faction in member.Factions)
            {
                if (name.Length == 0 || string.CompareOrdinal(faction.Id, name) < 0)
                    name = faction.Id;
            }
        }
        var grid = CompOrNull<MobLeashComponent>(uid)?.HomeGrid ?? Transform(uid).GridUid ?? EntityUid.Invalid;
        var ev = new MobGroupKeyEvent(grid, name);
        RaiseLocalEvent(uid, ref ev);
        if (string.IsNullOrEmpty(ev.Name))
            return false;

        key = new MobGroupKey(ev.Grid, ev.Name);
        return true;
    }

    private void Index(EntityUid uid, MobGroupKey? key)
    {
        if (key is not { } found)
            return;

        if (!_members.TryGetValue(found, out var members))
        {
            members = new List<EntityUid>();
            _members[found] = members;
        }

        members.Add(uid);
    }

    private void Unindex(EntityUid uid, MobGroupKey? key)
    {
        if (key is not { } found || !_members.TryGetValue(found, out var members))
            return;

        members.Remove(uid);
        if (members.Count == 0)
            _members.Remove(found);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _tracked.Clear();
        _members.Clear();
        _cycle.Clear();
        _cycleIndex = 0;
    }
}
