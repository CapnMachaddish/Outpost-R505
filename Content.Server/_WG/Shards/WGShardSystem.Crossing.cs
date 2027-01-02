using System.Linq;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Shards;

/// <summary>Going from one zone to another, and who is in one.</summary>
public sealed partial class WGShardSystem
{
    [Dependency] private PullingSystem _pulling = default!;

    /// <summary>How long after a crossing somebody takes hold again of what they pulled. Before that, clients may not have both.</summary>
    private static readonly TimeSpan HoldAgain = TimeSpan.FromSeconds(0.3);

    private readonly List<(EntityUid Who, EntityUid Load, TimeSpan When)> _holds = new();

    /// <summary>
    /// Takes somebody to another zone, with what they sit in and what they pull. False if one of the two zones is being
    /// saved or isn't awake; then they can try again in a moment.
    /// </summary>
    public bool Cross(EntityUid who, WGShard to, EntityCoordinates where)
    {
        if (!IsOpen(to) || Transform(who).MapUid is not { } map || map == to.Map)
            return false;

        var known = TryGetShard(map, out var from);
        if (known && !IsOpen(from!))
            return false;

        Move(who, map, where);
        if (known)
            Tie(from!, to);

        var ev = new WGShardCrossedEvent(who, known ? from : null, to);
        RaiseLocalEvent(who, ref ev, true);
        return true;
    }

    /// <summary>Puts somebody elsewhere, with what they sit in and what they pull. For another zone there is <see cref="Cross"/>.</summary>
    /// <param name="map">The map they are on.</param>
    public void Move(EntityUid who, EntityUid map, EntityCoordinates where)
    {
        var root = Carrier(who, map);
        var pulled = CompOrNull<PullerComponent>(root)?.Pulling;
        if (pulled is { } thing && TryComp<PullableComponent>(thing, out var pullable))
            _pulling.TryStopPull(thing, pullable);

        _transform.SetCoordinates(root, where);
        if (pulled is not { } load || TerminatingOrDeleted(load))
            return;

        _transform.SetCoordinates(load, where);
        _holds.Add((root, load, _timing.CurTime + HoldAgain));
    }

    private void TakeHold()
    {
        for (var i = _holds.Count - 1; i >= 0; i--)
        {
            var (who, load, when) = _holds[i];
            if (_timing.CurTime < when)
                continue;

            _holds.RemoveAt(i);
            if (TerminatingOrDeleted(who) || TerminatingOrDeleted(load) || Transform(who).MapUid != Transform(load).MapUid)
                continue;

            // One of them may have found something else to do meanwhile.
            if (CompOrNull<PullerComponent>(who)?.Pulling == null && CompOrNull<PullableComponent>(load)?.Puller == null)
                _pulling.TryStartPull(who, load);
        }
    }

    /// <summary>What has to be moved so that somebody moves: the vehicle they are in, whoever carries them, or themselves.</summary>
    public EntityUid Carrier(EntityUid who, EntityUid map)
    {
        var carrier = who;
        for (var at = Transform(who).ParentUid; at.IsValid() && at != map; at = Transform(at).ParentUid)
        {
            if (GoesAlong(at))
                carrier = at;
        }

        return carrier;
    }

    /// <summary>Everybody a zone is home to for the moment. In a vehicle or on somebody's shoulders it is the one that carries them.</summary>
    public HashSet<EntityUid> PeopleIn(EntityUid map)
    {
        var people = BodiesIn(map).Select(uid => Carrier(uid, map)).ToHashSet();

        // Somebody on the shoulders of one who is there already.
        people.RemoveWhere(uid => Up(uid, map).Any(people.Contains));
        return people;
    }

    /// <summary>The same people by their own bodies, also those who are carried or in a vehicle.</summary>
    public IEnumerable<EntityUid> BodiesIn(EntityUid map) => Bodies().Where(uid => Transform(uid).MapUid == map);

    /// <summary>Bodies with somebody in them or at their controls, and those whose players have left.</summary>
    private HashSet<EntityUid> Bodies()
    {
        var people = new HashSet<EntityUid>();
        var minds = AllEntityQuery<MindContainerComponent, TransformComponent>();
        while (minds.MoveNext(out var uid, out var mind, out var xform))
        {
            if (xform.MapUid != null && mind.HasMind && !HasComp<GhostComponent>(uid))
                people.Add(uid);
        }

        var players = AllEntityQuery<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != null && !HasComp<GhostComponent>(uid))
                people.Add(uid);
        }

        var sleepers = AllEntityQuery<WGShardSleeperComponent, TransformComponent>();
        while (sleepers.MoveNext(out var uid, out var sleeper, out var xform))
        {
            if (xform.MapUid != null && sleeper.User != Guid.Empty)
                people.Add(uid);
        }

        return people;
    }

    private IEnumerable<EntityUid> Up(EntityUid uid, EntityUid map)
    {
        for (var at = Transform(uid).ParentUid; at.IsValid() && at != map; at = Transform(at).ParentUid)
        {
            yield return at;
        }
    }
}