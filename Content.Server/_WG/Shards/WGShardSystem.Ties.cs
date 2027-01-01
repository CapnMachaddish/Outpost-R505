using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Shards.Load;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;

namespace Content.Server._WG.Shards;

/// <summary>A file of a zone that is written and doesn't count yet.</summary>
internal sealed record WGNewFile(WGShard Shard, string Name, WGShardWriter Writer, Dictionary<Guid, Guid> People, int Things);

/// <summary>A save of some zones of which all count or none does.</summary>
internal sealed class WGJointSave
{
    public readonly List<WGShard> Members = new();

    /// <summary>Those that no job of their own was working on, and that have to go on afterwards.</summary>
    public readonly List<WGShard> Borrowed = new();

    public readonly List<WGNewFile> Files = new();

    /// <summary>Ties made while it was at work. It may have written somebody twice, or not at all.</summary>
    public readonly List<(WGShard, WGShard)> Late = new();
}

/// <summary>
/// Keeps anything from being in the files of two zones, or a person from being in none. Zones that somebody went between
/// are tied until they are saved, and tied zones are saved together: nobody goes from one to the other meanwhile, and the
/// rows that say which files count change all at once.
/// </summary>
public sealed partial class WGShardSystem
{
    /// <summary>How often a joint save starts over because somebody went between its zones by other means than a gate.</summary>
    private const int JointTries = 4;

    /// <summary>Zones a joint save has let go of. What they wanted meanwhile is seen to in the next tick.</summary>
    private readonly List<WGShard> _released = new();

    private void InitializeTies()
    {
        SubscribeLocalEvent<MindContainerComponent, MapUidChangedEvent>(OnPersonMoved);
    }

    /// <summary>Whether people can go in and out of a zone now.</summary>
    public bool IsOpen(WGShard shard) => shard is { State: WGShardState.Awake, Joint: null, Goal: not WGShardGoal.Gone, Map: not null };

    /// <summary>Ties two zones, for whoever moves things between them without anybody going along.</summary>
    public void Tie(WGShard one, WGShard other)
    {
        if (one == other || !_shards.ContainsKey(one.Id) || !_shards.ContainsKey(other.Id) || !HasGround(one) || !HasGround(other))
            return;

        one.Tied.Add(other);
        other.Tied.Add(one);
        foreach (var joint in new[] { one.Joint, other.Joint }.OfType<WGJointSave>().Distinct())
        {
            joint.Late.Add((one, other));
        }
    }

    /// <summary>
    /// Whether a zone is more than its files. One that isn't was saved when the last one had left it, so there is nothing
    /// to save it together with others for.
    /// </summary>
    private static bool HasGround(WGShard shard) => shard is { Map: not null, Emptying: false };

    /// <summary>However somebody gets to another zone, it has to be known.</summary>
    private void OnPersonMoved(Entity<MindContainerComponent> ent, ref MapUidChangedEvent args)
    {
        if (!_enabled || args.NewMap == null && args.OldMap == null || TerminatingOrDeleted(ent) || HasComp<GhostComponent>(ent) || !ent.Comp.HasMind && !HasComp<WGShardSleeperComponent>(ent))
            return;

        var traveller = EnsureComp<WGShardTravellerComponent>(ent);
        if (args.OldMap is { } old && TryComp<WGShardComponent>(old, out var left))
            traveller.Last = left.Id;
        if (args.NewMap is not { } map || !TryGetShard(map, out var here))
            return;

        // By way of a place that is no zone, such as the inside of a vehicle, it is the same.
        if (traveller.Last is { } last && _shards.TryGetValue(last, out var from))
            Tie(from, here);
        traveller.Last = here.Id;
    }

    /// <summary>A zone that is no more. What it stood between is tied directly.</summary>
    private static void Untie(WGShard shard)
    {
        var others = shard.Tied.ToList();
        shard.Tied.Clear();
        foreach (var one in others)
        {
            one.Tied.Remove(shard);
            one.Tied.UnionWith(others.Where(other => other != one));
        }
    }

    /// <summary>A zone and all that are tied to it, also by way of others.</summary>
    private static List<WGShard> Group(WGShard shard)
    {
        var group = new List<WGShard> { shard };
        for (var i = 0; i < group.Count; i++)
        {
            group.AddRange(group[i].Tied.Where(other => !group.Contains(other)));
        }

        return group;
    }

    /// <summary>
    /// Whether a zone had better wait to be saved. Where many people come and go stands still as seldom as can be, so those
    /// that are tied to such a place wait for its turn.
    /// </summary>
    private bool WaitsItsTurn(WGShard shard)
    {
        return _blinkMinutes > 0 && shard.Tied.Count > 0
               && Group(shard).Exists(other => other != shard && Keeps(other) == WGShardKeep.People && _timing.CurTime - other.RunsSince < Turn(other));
    }

    /// <summary>The least time between two saves of a zone that others wait for, while empty zones have to go soon.</summary>
    internal TimeSpan SoonestSave = TimeSpan.FromMinutes(1);

    /// <summary>How long a zone runs before it is saved for the sake of those that wait for it.</summary>
    private TimeSpan Turn(WGShard shard)
    {
        var interval = Interval(shard);
        return _load.Step >= WGShardLoadStep.StoreSoon && interval > SoonestSave ? SoonestSave : interval;
    }

    /// <summary>
    /// Writes a zone to a new file, and with it every zone that is tied to it. This one stands still already. When it is
    /// over, the new files are the ones that count. Whoever calls decides whether the zone goes on.
    /// </summary>
    private IEnumerable<NextTick> Save(WGShard shard, EntityUid map)
    {
        var before = shard.File;
        for (var tries = 0;;)
        {
            WGJointSave? joint;
            shard.Waiting = true;
            try
            {
                while (true)
                {
                    yield return default;
                    if (shard.Joint != null)
                        continue;

                    // Another zone's save took it along, and it has stood still since.
                    if (shard.File != before)
                        yield break;

                    if (TryJoin(shard, out joint))
                        break;
                }
            }
            finally
            {
                shard.Waiting = false;
            }

            try
            {
                foreach (var wait in WriteAll(shard, joint))
                {
                    yield return wait;
                }

                if (joint.Late.Count == 0)
                {
                    foreach (var wait in MakeCount(joint))
                    {
                        yield return wait;
                    }

                    yield break;
                }

                if (++tries == JointTries)
                    throw new InvalidOperationException("Somebody kept going between zones that are saved together.");
            }
            finally
            {
                Release(joint);
            }
        }
    }

    /// <summary>Gets hold of a zone and those tied to it. False if something else is being done to one of them.</summary>
    private bool TryJoin(WGShard shard, [NotNullWhen(true)] out WGJointSave? joint)
    {
        joint = null;
        var group = Group(shard);
        if (group.Exists(other => other.Joint != null || other.Map == null || other.Busy && !other.Waiting && other != shard))
            return false;

        joint = new WGJointSave();
        joint.Members.AddRange(group);
        foreach (var member in group)
        {
            member.Joint = joint;
            if (member.Busy || member == shard)
                continue;

            member.Busy = true;
            joint.Borrowed.Add(member);
        }

        return true;
    }

    private IEnumerable<NextTick> WriteAll(WGShard leader, WGJointSave joint)
    {
        foreach (var member in joint.Members)
        {
            // Every file is being written on a thread of its own, and a zone is read faster than that.
            while (joint.Files.Count(file => !file.Writer.Written.IsCompleted) >= AtOnce)
            {
                yield return default;
            }

            var map = member.Map!.Value;
            var awake = joint.Borrowed.Contains(member);
            var emptySince = member.EmptySince;
            if (awake)
            {
                _maps.SetPaused(map, true);
                SetState(member, WGShardState.Blinking);
            }

            foreach (var wait in Write(leader, member, map, joint))
            {
                yield return wait;
            }

            if (!awake)
                continue;

            Resume(member, map);
            member.EmptySince = emptySince;
        }

        while (joint.Files.Exists(file => !file.Writer.Written.IsCompleted))
        {
            yield return default;
        }
    }

    private void Release(WGJointSave joint)
    {
        foreach (var file in joint.Files)
        {
            file.Writer.Dispose();
        }

        foreach (var member in joint.Members)
        {
            member.Joint = null;
        }

        foreach (var member in joint.Borrowed)
        {
            // Something went wrong while it stood still.
            if (member is { State: WGShardState.Blinking, Map: { } map } && !TerminatingOrDeleted(map))
                Resume(member, map);

            member.Busy = false;
            _released.Add(member);
        }
    }
}