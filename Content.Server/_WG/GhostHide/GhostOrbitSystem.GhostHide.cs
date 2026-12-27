using Content.Server._WG.GhostEvents;
using Content.Server._WG.GhostHide;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Follower.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Ghost;

// Leaves whoever a player hid from their ghost out of what the ghost menu is told.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private WGGhostHideSystem _hides = default!;

    /// <summary>
    /// A list without the players its viewer hid: their bodies and ghosts, what is happening to them, their ghosts among the
    /// orbits, their name on a ship and their place in a planet's count. The list may be changed.
    /// </summary>
    private List<GhostOrbitTarget> WithoutHidden(EntityUid viewer, List<GhostOrbitTarget> targets, bool isAdmin)
    {
        if (!_hides.AnyActive || !TryComp<ActorComponent>(viewer, out var actor) || _hides.HiddenFrom(actor.PlayerSession.UserId) is not { } hidden)
            return targets;

        var user = actor.PlayerSession.UserId;
        var orbited = OrbitedBy(hidden, isAdmin);
        var names = _hides.NamesOf(user);
        var shown = new List<GhostOrbitTarget>(targets.Count);
        foreach (var target in targets)
        {
            if (Shown(user, target, orbited, names) is { } kept)
                shown.Add(kept);
        }

        CountPlanets(shown, isAdmin);
        return shown;
    }

    /// <summary>One target as a player with hides may see it, or null when it is somebody they hid.</summary>
    private GhostOrbitTarget? WithoutHidden(NetUserId viewer, GhostOrbitTarget? target, bool isAdmin)
    {
        return target is { } known && _hides.HiddenFrom(viewer) is { } hidden ? Shown(viewer, known, OrbitedBy(hidden, isAdmin), _hides.NamesOf(viewer)) : target;
    }

    private GhostOrbitTarget? Shown(NetUserId viewer, GhostOrbitTarget target, Dictionary<NetEntity, int> orbited, HashSet<string> names)
    {
        if (!TryGetEntity(target.Entity, out var uid) || _hides.Hides(viewer, uid.Value) || target.EventKey is { } key && HiddenEvent(viewer, key))
            return null;

        if (orbited.TryGetValue(target.Entity, out var gone))
            target.Followers = Math.Max(0, target.Followers - gone);
        if (target.Category == GhostOrbitCategory.Ship && (target.OwnerName is { } name && names.Contains(name) || HiddenOwner(viewer, uid.Value, target)))
        {
            target.Owner = NetEntity.Invalid;
            target.OwnerName = null;
        }

        return target;
    }

    /// <summary>How many of the hidden players' ghosts orbit each thing, by the rules of <see cref="CountFollowers"/>.</summary>
    private Dictionary<NetEntity, int> OrbitedBy(IReadOnlySet<NetUserId> hidden, bool isAdmin)
    {
        var orbited = new Dictionary<NetEntity, int>();
        foreach (var user in hidden)
        {
            if (!_player.TryGetSessionById(user, out var session) || session.AttachedEntity is not { } ghost || !_ghostQuery.HasComp(ghost)
                || !isAdmin && _admin.IsAdmin(session) || !TryComp<FollowerComponent>(ghost, out var follower) || !TryGetNetEntity(follower.Following, out var target))
                continue;

            orbited[target.Value] = orbited.GetValueOrDefault(target.Value) + 1;
        }

        return orbited;
    }

    /// <summary>Whether a live event is about somebody a player hid, names them or was pinged by them.</summary>
    private bool HiddenEvent(NetUserId viewer, string key)
    {
        if (!_live.TryGet(key, out var ev))
            return false;

        return _hides.Hides(viewer, ev.Target) || ev.Other is { } other && _hides.Hides(viewer, other)
            || ev.Author is { } author && _player.TryGetSessionByUsername(author, out var session) && _hides.Hides(viewer, session.UserId);
    }

    /// <summary>Whether a ship is on the account of somebody a player hid, or linked to one of their bodies.</summary>
    private bool HiddenOwner(NetUserId viewer, EntityUid ship, GhostOrbitTarget target)
    {
        return TryComp<ShipOwnershipComponent>(ship, out var ownership) && _hides.Hides(viewer, ownership.OwnerUserId)
            || TryGetEntity(target.Owner, out var owner) && _hides.Hides(viewer, owner.Value);
    }

    /// <summary>The auto-observer's rows without what is about somebody its player hid.</summary>
    public List<WGGhostWatchRow> WatchRows(ICommonSession viewer)
    {
        var rows = WatchRows(_admin.IsAdmin(viewer));
        if (_hides.HiddenFrom(viewer.UserId) != null)
            rows.RemoveAll(row => HiddenEvent(viewer.UserId, row.Key) || !TryGetEntity(row.Entity, out var uid) || _hides.Hides(viewer.UserId, uid.Value));

        return rows;
    }

    /// <summary>The notices of the last few minutes without those about somebody the viewer hid.</summary>
    private List<GhostNoticeEvent> MissedBy(NetUserId viewer)
    {
        var missed = _notices.Missed();
        if (_hides.HiddenFrom(viewer) != null)
            missed.RemoveAll(notice => !TryGetEntity(notice.Source, out var source) || _hides.Hides(viewer, source.Value));

        return missed;
    }
}
