using System.Linq;
using Content.Shared._WG.GhostHide;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mech.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Polymorph;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.GhostHide;

// Which bodies are whose, and what each player with hides in force is told to leave out.
public sealed partial class WGGhostHideSystem
{
    [Dependency] private SharedMindSystem _minds = default!;

    /// <summary>Who played each body last, corpses and ghosts among them, and the bodies of each player this round.</summary>
    private readonly Dictionary<EntityUid, NetUserId> _playedBy = new();
    private readonly Dictionary<NetUserId, HashSet<EntityUid>> _bodies = new();

    private void InitializeBodies()
    {
        SubscribeLocalEvent<PlayerAttachedEvent>(args =>
        {
            Note(args.Entity, args.Player.UserId);
            if (_hides.ContainsKey(args.Player.UserId))
                _changed.Add(args.Player.UserId);
        });
        SubscribeLocalEvent<PlayerDetachedEvent>(args =>
        {
            if (_hides.ContainsKey(args.Player.UserId))
                _changed.Add(args.Player.UserId);
        });
        SubscribeLocalEvent<MindContainerComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _playedBy.Clear();
            _bodies.Clear();
            _changed.UnionWith(_active.Keys);
        });
    }

    /// <summary>A body whose player is away changes with nobody attached to the new one.</summary>
    private void OnPolymorphed(Entity<MindContainerComponent> ent, ref PolymorphedEvent args)
    {
        if (PlayerOf(ent) is { } user)
            Note(args.NewEntity, user);
    }

    /// <summary>Notes that a body is a player's from now on, and has those look again whom it is hidden from.</summary>
    private void Note(EntityUid uid, NetUserId user)
    {
        if (_playedBy.TryGetValue(uid, out var before))
        {
            if (before == user)
            {
                Look(user);
                return;
            }

            _bodies.GetValueOrDefault(before)?.Remove(uid);
            Look(before);
        }

        _playedBy[uid] = user;
        var bodies = _bodies.GetOrNew(user);
        foreach (var gone in bodies.Where(old => TerminatingOrDeleted(old)).ToArray())
        {
            bodies.Remove(gone);
            _playedBy.Remove(gone);
        }

        bodies.Add(uid);
        Look(user);
    }

    /// <summary>Has everybody look again who hid a player.</summary>
    private void Look(NetUserId hidden)
    {
        foreach (var (viewer, users) in _active)
        {
            if (users.Contains(hidden))
                _changed.Add(viewer);
        }
    }

    /// <summary>Whose body it is: whoever's mind is in it, else whoever played it last this round.</summary>
    private NetUserId? PlayerOf(EntityUid uid)
    {
        if (TryComp<MindContainerComponent>(uid, out var container) && TryComp<MindComponent>(container.Mind, out var mind) && mind.UserId is { } user)
            return user;

        return _playedBy.TryGetValue(uid, out var last) ? last : null;
    }

    /// <summary>Who is in a mech, which only seats one.</summary>
    private EntityUid? PilotOf(EntityUid uid) => TryComp<MechComponent>(uid, out var mech) ? mech.PilotSlot.ContainedEntity : null;

    /// <summary>Every body and ghost of a player that is still there.</summary>
    private HashSet<EntityUid> BodiesOf(NetUserId user)
    {
        var bodies = new HashSet<EntityUid>();
        if (_bodies.TryGetValue(user, out var played))
            bodies.UnionWith(played);
        if (_minds.TryGetMind(user, out _, out var mind))
        {
            if (mind.OwnedEntity is { } owned)
                bodies.Add(owned);
            if (mind.VisitingEntity is { } visited)
                bodies.Add(visited);
        }

        bodies.RemoveWhere(uid => TerminatingOrDeleted(uid) || PlayerOf(uid) is { } now && now != user);
        return bodies;
    }

    /// <summary>The names of the characters that those hidden from a player now played this round.</summary>
    public HashSet<string> NamesOf(NetUserId viewer)
    {
        return _active.TryGetValue(viewer, out var hidden)
            ? hidden.SelectMany(who => BodiesOf(who)).Select(body => Name(body)).ToHashSet()
            : new HashSet<string>();
    }

    /// <summary>Works out whether a player's hides are in force and tells the client what to leave out, if that changed.</summary>
    private void Refresh(NetUserId user)
    {
        if (!_player.TryGetSessionById(user, out var session))
        {
            _active.Remove(user);
            _sent.Remove(user);
            return;
        }

        var left = new HashSet<NetEntity>();
        if (_enabled && _hides.TryGetValue(user, out var hides) && hides.Count > 0
            && session.AttachedEntity is { Valid: true } ghost && HasComp<GhostComponent>(ghost) && !_admin.IsAdmin(session))
        {
            var hidden = hides.Select(hide => new NetUserId(hide.HiddenUserId)).ToHashSet();
            _active[user] = hidden;
            foreach (var body in hidden.SelectMany(who => BodiesOf(who)))
            {
                left.Add(GetNetEntity(body));
            }

            if (TryComp<FollowerComponent>(ghost, out var follower) && Hides(user, follower.Following))
                _follower.StopFollowingEntity(ghost, follower.Following);
        }
        else
        {
            _active.Remove(user);
        }

        if (left.SetEquals(_sent.GetValueOrDefault(user) ?? new HashSet<NetEntity>()))
            return;

        if (left.Count > 0)
            _sent[user] = left;
        else
            _sent.Remove(user);
        RaiseNetworkEvent(new WGGhostHiddenEvent(left.ToList()), session.Channel);
    }
}
