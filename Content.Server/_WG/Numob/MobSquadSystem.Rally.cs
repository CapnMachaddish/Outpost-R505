using System.Numerics;
using Content.Server.NPC.HTN;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Numob;

/// <summary>Raised on a squad member before it follows its squad's rally; cancelled, it stays out, as a crewman at the shuttle console does.</summary>
[ByRefEvent]
public record struct MobSquadRallyJoinEvent(bool Cancelled = false);

/// <summary>
/// Raised on a rally's leader to pick the rally point: a handler fills <see cref="Places"/>, the best first, and sets
/// <see cref="Handled"/>. Handled with no places, there is nowhere to rally. Unhandled, the squad rallies on the
/// follower nearest its middle.
/// </summary>
[ByRefEvent]
public record struct MobSquadRallyPointEvent(
    IReadOnlyList<EntityUid> Followers,
    IReadOnlyList<EntityUid> Hostiles,
    List<EntityCoordinates> Places,
    bool Handled = false);

/// <summary>
/// Raised on each rally follower, and on the leader, every squad update while the squad rallies, and once when the
/// rally ends with <see cref="Posture"/> None. <see cref="Previous"/> differs from it on the update the posture changed.
/// </summary>
[ByRefEvent]
public readonly record struct MobSquadRallyEvent(
    MobSquadRallyPosture Posture,
    MobSquadRallyPosture Previous,
    EntityUid Leader,
    IReadOnlyList<EntityUid> Hostiles);

/// <summary>
/// The rally retreat (<see cref="MobSquadRetreatMode.Rally"/>): a squad that has lost members, or whose confidence
/// drops below its retreat share in contact, stops meeting the hostile one or two at a time. Its followers gather at a
/// rally point a module picks (<see cref="MobSquadRallyPointEvent"/>), hold it with every hostile out of sight held,
/// and push together once the hostile leaves them alone. Its leader is a member that rallies
/// (<see cref="MobSquadComponent.Rallies"/>); with none left, each member fights on alone.
/// </summary>
public sealed partial class MobSquadSystem
{
    [Dependency] private HTNSystem _htn = default!;

    /// <summary>How long past each squad update the followers' memory of the hostiles they hold against lasts.</summary>
    private static readonly TimeSpan RallyKnownFor = TimeSpan.FromSeconds(5);

    private readonly List<EntityUid> _rallyFollowers = new();
    private readonly List<EntityUid> _rallyHostiles = new();
    private readonly List<EntityCoordinates> _rallyPlaces = new();
    private readonly List<EntityUid> _rallyGone = new();

    /// <summary>The posture of the rally the mob follows, or None.</summary>
    public MobSquadRallyPosture GetRally(EntityUid uid)
    {
        return TryGetGroup(uid, out var group) && group.Followers.Contains(uid) ? group.Rally : MobSquadRallyPosture.None;
    }

    /// <summary>Whether any squad of the group is rallying, so those of it outside the rally leave the hunting to it.</summary>
    public bool IsRallying(MobGroupKey key)
    {
        foreach (var group in _roster.Groups.Values)
        {
            if (group.Key == key && group.Rally != MobSquadRallyPosture.None)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Where the mob stands while its squad holds a rally, and how close it gets: its own place, else the rally point.
    /// </summary>
    public bool TryGetRallyPlace(EntityUid uid, out EntityCoordinates place, out float range)
    {
        place = default;
        range = 0f;
        if (!TryComp<MobSquadComponent>(uid, out var squad) || !TryGetGroup(uid, out var group)
            || group.Rally != MobSquadRallyPosture.Hold || !group.Followers.Contains(uid))
            return false;

        if (group.Places.TryGetValue(uid, out place))
        {
            range = squad.RallyPlaceRange;
            return true;
        }

        place = group.RallyPoint;
        range = squad.RallySpread;
        return place.IsValid(EntityManager);
    }

    /// <summary>Counts a member who went down towards the squad's next rally.</summary>
    private void NoteFallen(MobGroupKey key, EntityUid member, TimeSpan now)
    {
        if (!HasComp<ActorComponent>(member))
            FallenOf(key).TryAdd(member, now);
    }

    /// <summary>When each mob of the group went down.</summary>
    private Dictionary<EntityUid, TimeSpan> FallenOf(MobGroupKey key)
    {
        if (!_fallen.TryGetValue(key, out var fallen))
            _fallen[key] = fallen = new Dictionary<EntityUid, TimeSpan>();
        return fallen;
    }

    /// <summary>
    /// Calls, keeps or ends the squad's rally. True while the squad rallies, so the waves retreat stays out of it and,
    /// while it holds, nobody takes a role that sends it off.
    /// </summary>
    private bool UpdateRally(MobSquadGroup group, in MobSquadSettings lead, TimeSpan now, bool contact, out bool mode)
    {
        mode = false;
        foreach (var member in group.Members)
        {
            mode |= Comp<MobSquadComponent>(member).RetreatMode == MobSquadRetreatMode.Rally;
            if (!_senses.IsFighting(member))
                NoteFallen(group.Key, member, now);
        }

        if (!mode)
        {
            if (group.Rally != MobSquadRallyPosture.None)
                EndRally(group);
            return false;
        }

        var leader = PickRallyLeader(group);
        GatherRally(group);
        if (group.Rally == MobSquadRallyPosture.None)
        {
            if (leader is not { } caller || now < group.NextRallyCall)
                return false;

            var squad = Comp<MobSquadComponent>(caller);
            var fresh = 0;
            var fallen = FallenOf(group.Key);
            foreach (var (member, at) in fallen)
            {
                if (now >= at + squad.RallyLossMemory)
                    fallen.Remove(member);
                else if (at > group.LossesSpent)
                    fresh++;
            }

            var losing = squad.RallyLosses > 0 && fresh >= squad.RallyLosses
                         || contact && group.Confidence < lead.RetreatBelow;
            if (!losing || _rallyFollowers.Count < squad.RallyMembers || _rallyHostiles.Count == 0)
                return false;

            group.RallyLeader = caller;
            group.RallyContact = now;
            group.RallyAware = now;
            if (FormRally(group, caller, now))
                return true;

            group.RallyLeader = null;
            group.NextRallyCall = now + squad.RallyRetry;
            return false;
        }

        if (leader is not { } kept || _rallyFollowers.Count < Comp<MobSquadComponent>(kept).RallyHoldMembers)
        {
            EndRally(group);
            return false;
        }

        group.RallyLeader = kept;
        var settings = Comp<MobSquadComponent>(kept);
        SyncFollowers(group);

        if (_rallyHostiles.Count > 0)
            group.RallyAware = now;
        else if (now >= group.RallyAware + settings.RallyAbsentGrace)
        {
            EndRally(group);
            return false;
        }

        foreach (var follower in group.Followers)
        {
            if (!TryComp<MobSensesComponent>(follower, out var senses))
                continue;

            // The squad's memory of the hostiles it holds against outlasts any one member's while it stands together.
            foreach (var hostile in _rallyHostiles)
            {
                _senses.Report(follower, hostile, keepUntil: now + RallyKnownFor);
            }

            foreach (var entry in senses.Known)
            {
                if (entry.Visible)
                    group.RallyContact = now;
            }
        }

        if (now >= group.RallyContact + settings.RallyGiveUp)
        {
            EndRally(group);
            return false;
        }

        if (group.Rally == MobSquadRallyPosture.Push)
        {
            // Out of contact the push is spent: back to a rally point, wherever one can now be had. A new hold tells
            // the followers itself.
            if (now >= group.RallySince + settings.RallyPushTime && now >= group.RallyContact + settings.RallyPushLull)
            {
                if (FormRally(group, kept, now))
                    return true;

                EndRally(group);
                return false;
            }

            RaiseRally(group, MobSquadRallyPosture.Push);
            return true;
        }

        var quietSince = group.RallyContact > group.RallySince ? group.RallyContact : group.RallySince;
        if (now < quietSince + settings.RallyHoldQuiet || !Gathered(group, settings) && now < group.RallySince + settings.RallyHoldLimit)
        {
            RaiseRally(group, MobSquadRallyPosture.Hold);
            return true;
        }

        group.Rally = MobSquadRallyPosture.Push;
        group.RallySince = now;
        StirFollowers(group);
        RaiseRally(group, MobSquadRallyPosture.Hold);
        return true;
    }

    /// <summary>
    /// The member that leads the rally: the one already leading while it can, else the squad's leader if it rallies,
    /// else the first member on its feet that rallies.
    /// </summary>
    private EntityUid? PickRallyLeader(MobSquadGroup group)
    {
        if (group.RallyLeader is { } current && CanLeadRally(group, current))
            return current;
        if (group.Leader is { } chosen && CanLeadRally(group, chosen))
            return chosen;

        foreach (var member in group.Members)
        {
            if (CanLeadRally(group, member))
                return member;
        }

        return null;
    }

    private bool CanLeadRally(MobSquadGroup group, EntityUid member)
    {
        return group.Members.Contains(member)
               && TryComp<MobSquadComponent>(member, out var squad) && squad.Rallies
               && _mobState.IsAlive(member) && _senses.IsFighting(member) && !HasComp<ActorComponent>(member);
    }

    /// <summary>
    /// Lists in <see cref="_rallyFollowers"/> the members on their feet that join the rally, and in
    /// <see cref="_rallyHostiles"/> the fighting hostiles any member knows of.
    /// </summary>
    private void GatherRally(MobSquadGroup group)
    {
        _rallyFollowers.Clear();
        _rallyHostiles.Clear();
        foreach (var member in group.Members)
        {
            if (TryComp<MobSensesComponent>(member, out var senses))
            {
                foreach (var entry in senses.Known)
                {
                    if (!_rallyHostiles.Contains(entry.Uid) && _senses.IsFighting(entry.Uid))
                        _rallyHostiles.Add(entry.Uid);
                }
            }

            if (!_mobState.IsAlive(member) || !_senses.IsFighting(member) || HasComp<ActorComponent>(member))
                continue;

            var join = new MobSquadRallyJoinEvent();
            RaiseLocalEvent(member, ref join);
            if (!join.Cancelled)
                _rallyFollowers.Add(member);
        }

        foreach (var hostile in group.Known.Keys)
        {
            if (!_rallyHostiles.Contains(hostile) && _senses.IsFighting(hostile))
                _rallyHostiles.Add(hostile);
        }
    }

    /// <summary>Drops followers who left the rally, keeping their places, and gives newcomers a spare place.</summary>
    private void SyncFollowers(MobSquadGroup group)
    {
        _rallyGone.Clear();
        foreach (var follower in group.Followers)
        {
            if (!_rallyFollowers.Contains(follower))
                _rallyGone.Add(follower);
        }

        foreach (var follower in _rallyGone)
        {
            ReleaseFollower(group, follower);
        }

        foreach (var follower in _rallyFollowers)
        {
            if (!group.Followers.Add(follower))
                continue;

            if (group.SparePlaces.Count > 0)
            {
                group.Places[follower] = group.SparePlaces[^1];
                group.SparePlaces.RemoveAt(group.SparePlaces.Count - 1);
            }

            Stir(follower);
        }
    }

    /// <summary>Takes back a follower's own rally place it could not walk to, so it holds near the rally point.</summary>
    public void DropRallyPlace(EntityUid uid)
    {
        if (TryGetGroup(uid, out var group))
            group.Places.Remove(uid);
    }

    private void ReleaseFollower(MobSquadGroup group, EntityUid follower)
    {
        group.Followers.Remove(follower);
        if (group.Places.Remove(follower, out var place))
            group.SparePlaces.Add(place);
        if (!TerminatingOrDeleted(follower))
            Stir(follower);
    }

    /// <summary>
    /// Puts the squad in a hold at a fresh rally point and gives each follower the nearest place. Expects the rally
    /// lists to be current. False when there is nowhere to rally.
    /// </summary>
    private bool FormRally(MobSquadGroup group, EntityUid leader, TimeSpan now)
    {
        _rallyPlaces.Clear();
        var ask = new MobSquadRallyPointEvent(_rallyFollowers, _rallyHostiles, _rallyPlaces);
        RaiseLocalEvent(leader, ref ask);
        if (!ask.Handled && MiddleFollower() is { } middle)
            _rallyPlaces.Add(Transform(middle).Coordinates);
        if (_rallyPlaces.Count == 0)
            return false;

        var previous = group.Rally;
        group.RallyPoint = _rallyPlaces[0];
        group.Places.Clear();
        group.SparePlaces.Clear();
        // The best places are first; the rest are kept for whoever joins late.
        for (var i = _rallyPlaces.Count - 1; i >= _rallyFollowers.Count; i--)
        {
            group.SparePlaces.Add(_rallyPlaces[i]);
            _rallyPlaces.RemoveAt(i);
        }

        group.Followers.Clear();
        foreach (var follower in _rallyFollowers)
        {
            group.Followers.Add(follower);
            if (_rallyPlaces.Count == 0)
                continue;

            var here = _transform.GetWorldPosition(follower);
            var nearest = 0;
            var best = float.MaxValue;
            for (var i = 0; i < _rallyPlaces.Count; i++)
            {
                var distance = Vector2.DistanceSquared(_transform.ToMapCoordinates(_rallyPlaces[i]).Position, here);
                if (distance >= best)
                    continue;

                best = distance;
                nearest = i;
            }

            group.Places[follower] = _rallyPlaces[nearest];
            _rallyPlaces.RemoveAt(nearest);
        }

        group.Rally = MobSquadRallyPosture.Hold;
        group.RallySince = now;
        StirFollowers(group);
        RaiseRally(group, previous);
        foreach (var member in group.Followers)
        {
            _ai.Log(member, MobDecisionKind.Retreat, null, group.Confidence);
        }

        return true;
    }

    /// <summary>The follower standing nearest the followers' middle.</summary>
    private EntityUid? MiddleFollower()
    {
        if (_rallyFollowers.Count == 0)
            return null;

        var middle = Vector2.Zero;
        foreach (var follower in _rallyFollowers)
        {
            middle += _transform.GetWorldPosition(follower);
        }

        middle /= _rallyFollowers.Count;
        EntityUid? best = null;
        var closest = float.MaxValue;
        foreach (var follower in _rallyFollowers)
        {
            var distance = Vector2.DistanceSquared(_transform.GetWorldPosition(follower), middle);
            if (distance >= closest)
                continue;

            closest = distance;
            best = follower;
        }

        return best;
    }

    /// <summary>Whether most of those with a place, and the hold's least at that, stand in it.</summary>
    private bool Gathered(MobSquadGroup group, MobSquadComponent settings)
    {
        var there = 0;
        var range = Math.Max(1f, settings.RallyPlaceRange * 2f);
        foreach (var (follower, place) in group.Places)
        {
            if (Transform(follower).Coordinates.TryDistance(EntityManager, place, out var distance) && distance <= range)
                there++;
        }

        return there >= Math.Max(settings.RallyHoldMembers, (group.Places.Count + 1) / 2);
    }

    /// <summary>Ends the rally: every follower fights alone again, and the losses so far are spent.</summary>
    private void EndRally(MobSquadGroup group)
    {
        var previous = group.Rally;
        var leader = group.RallyLeader;
        group.Rally = MobSquadRallyPosture.None;
        group.LossesSpent = _timing.CurTime;
        if (leader != null)
            RaiseRally(group, previous);

        _rallyGone.Clear();
        _rallyGone.AddRange(group.Followers);
        foreach (var follower in _rallyGone)
        {
            ReleaseFollower(group, follower);
        }

        group.Places.Clear();
        group.SparePlaces.Clear();
        group.RallyLeader = null;
        group.RallyPoint = EntityCoordinates.Invalid;
    }

    /// <summary>Tells the followers and the leader where the rally stands.</summary>
    private void RaiseRally(MobSquadGroup group, MobSquadRallyPosture previous)
    {
        if (group.RallyLeader is not { } leader)
            return;

        var ev = new MobSquadRallyEvent(group.Rally, previous, leader, _rallyHostiles);
        foreach (var follower in group.Followers)
        {
            RaiseLocalEvent(follower, ref ev);
        }

        if (!group.Followers.Contains(leader) && !TerminatingOrDeleted(leader))
            RaiseLocalEvent(leader, ref ev);
    }

    private void StirFollowers(MobSquadGroup group)
    {
        foreach (var follower in group.Followers)
        {
            Stir(follower);
        }
    }

    /// <summary>Has a member look round and plan afresh, so a change of posture takes on this tick.</summary>
    private void Stir(EntityUid uid)
    {
        _senses.Rethink(uid);
        if (TryComp<HTNComponent>(uid, out var htn))
            _htn.Replan(htn);
    }

    /// <summary>
    /// Holds every hostile a follower of a holding rally can't see right now, so it covers the way in instead of going
    /// looking. The sense pass works out which from its own sight rays, within the squad range.
    /// </summary>
    private void HoldForRally(Entity<MobSquadComponent> ent, ref MobSenseHostilesEvent args)
    {
        if (GetRally(ent) != MobSquadRallyPosture.Hold)
            return;

        args.HoldUnseenRange = MathF.Max(args.HoldUnseenRange, ent.Comp.SquadRange);
    }
}
