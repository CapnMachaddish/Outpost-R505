using System.Linq;
using Content.Server._WG.GhostEvents;
using Content.Server._WG.Ordnance;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.Remade.Siege;
using Content.Server.Dragon;
using Content.Server.Nuke;
using Content.Server.Tesla.Components;
using Content.Server.Warps;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared._WG.Warheads;
using Content.Shared.Follower.Components;
using Content.Shared.Singularity.Components;

namespace Content.Server._WG.Ghost;

// The events the GhostEvents module has found, and how urgent the older points of interest are beside them.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private WGLiveEventSystem _live = default!;

    /// <summary>What the key of an event starts with that is listed by its component and not by the registry.</summary>
    private const string InterestKey = "interest:";

    /// <summary>How long one set of rows serves every auto-observer.</summary>
    private static readonly TimeSpan WatchShare = TimeSpan.FromSeconds(2);

    /// <summary>The last rows built for ordinary ghosts' auto-observers [0] and staff's [1].</summary>
    private readonly (List<WGGhostWatchRow> Rows, TimeSpan At)?[] _watchRows = new (List<WGGhostWatchRow>, TimeSpan)?[2];

    /// <summary>
    /// A row for each live event, named by its title. What it is about keeps its own row in its own section, so an
    /// event's target never counts as listed.
    /// </summary>
    private void AddLiveEvents(List<GhostOrbitTarget> targets, bool isAdmin)
    {
        // Those listed by their component come before this and have no counts of their own.
        for (var i = 0; i < targets.Count; i++)
        {
            var listed = targets[i];
            if (listed.Category != GhostOrbitCategory.Interest || listed.EventKey != null)
                continue;

            listed.EventKey = $"{InterestKey}{listed.Entity}";
            listed.Interest = WGLiveInterest.Of(listed.Urgency, listed.Kind, default, null);
            targets[i] = listed;
        }

        foreach (var ev in _live.Active(isAdmin))
        {
            if (!TryComp(ev.Target, out TransformComponent? xform))
                continue;

            var meta = MetaData(ev.Target);
            if (!Listable(ev.Target, xform, meta))
                continue;

            var target = new GhostOrbitTarget
            {
                Entity = GetNetEntity(ev.Target),
                Name = Loc.GetString(ev.Title),
                Category = GhostOrbitCategory.Interest,
                Detail = ev.Detail,
                Prototype = meta.EntityPrototype?.ID,
                Followers = CountFollowers(ev.Target, isAdmin),
                AdminOnly = ev.AdminOnly,
                Urgency = ev.Urgency,
                Kind = ev.Kind,
                EventKey = ev.Key,
                Interest = WGLiveInterest.Of(ev.Urgency, ev.Kind, ev.Stakes, _timing.CurTime - ev.Started),
                Username = isAdmin ? ev.Author : null,
                StartedAt = ev.Started,
            };
            SetPlace(ref target, xform);
            targets.Add(target);
        }
    }

    /// <summary>
    /// What is going on, in the few words the auto-observer needs: the menu's events, without the rest of its list. The rows are
    /// shared for a moment, but an event about something that has hidden since is left out of every answer.
    /// </summary>
    public List<WGGhostWatchRow> WatchRows(bool isAdmin)
    {
        return SharedWatchRows(isAdmin)
            .Where(row => row.Key.StartsWith(InterestKey, StringComparison.Ordinal) ? InterestShows(row.Entity) : _live.Shows(row.Key, isAdmin))
            .ToList();
    }

    private bool InterestShows(NetEntity entity)
    {
        return TryGetEntity(entity, out var uid) && !TerminatingOrDeleted(uid.Value) && !_people.Hidden(uid.Value);
    }

    private List<WGGhostWatchRow> SharedWatchRows(bool isAdmin)
    {
        var slot = isAdmin ? 1 : 0;
        var now = _timing.CurTime;
        if (_watchRows[slot] is { } known && now >= known.At && now - known.At < WatchShare)
            return known.Rows;

        RefreshGrouping();
        var targets = new List<GhostOrbitTarget>();
        AddInterests(targets, new HashSet<EntityUid>(), isAdmin);
        var rows = new List<WGGhostWatchRow>(targets.Count);
        foreach (var target in targets)
        {
            rows.Add(new WGGhostWatchRow
            {
                Key = target.EventKey ?? string.Empty,
                Entity = target.Entity,
                Title = target.Name,
                Detail = target.Detail,
                Kind = target.Kind,
                Urgency = target.Urgency,
                Interest = target.Interest,
            });
        }

        _watchRows[slot] = (rows, now);
        return rows;
    }

    /// <summary>
    /// Whether a ghost may point the others to something: what its own list has, or what it already follows.
    /// <paramref name="adminOnly"/> when only staff may be told of it.
    /// </summary>
    public bool MayPing(EntityUid ghost, EntityUid target, bool isAdmin, out bool adminOnly)
    {
        adminOnly = false;
        if (TerminatingOrDeleted(target) || !TryComp(target, out TransformComponent? xform) || !Listable(target, xform, MetaData(target)))
            return false;

        RefreshGrouping();
        var secret = xform.GridUid is { } grid && HullHidden(grid);
        if (!secret && BuildTarget(target, false) is { AdminOnly: false })
            return true;

        adminOnly = true;
        if (isAdmin && BuildTarget(target, true) != null)
            return true;

        // Something the list has no row for, such as an item. An admin's ghost or warp point is not to be told of.
        if (CompOrNull<FollowerComponent>(ghost)?.Following != target || _ghostQuery.HasComp(target)
            || TryComp<WarpPointComponent>(target, out var warp) && warp.AdminOnly)
            return false;

        adminOnly = secret;
        return isAdmin || !secret;
    }

    /// <summary>Whether a spot is aboard a hull only staff may be told of.</summary>
    public bool SecretSpot(EntityUid? grid)
    {
        RefreshGrouping();
        return grid is { } hull && HullHidden(hull);
    }

    /// <summary>How urgent a point of interest listed by its component is.</summary>
    private WGLiveEventUrgency InterestUrgency(EntityUid uid)
    {
        // Listed only once they are armed or planted.
        if (HasComp<WGWarheadComponent>(uid) || HasComp<NukeComponent>(uid) || HasComp<WGOrdnanceBeaconComponent>(uid))
            return WGLiveEventUrgency.Urgent;

        return HasComp<SingularityComponent>(uid) || HasComp<TeslaEnergyBallComponent>(uid) || HasComp<DragonRiftComponent>(uid)
            ? WGLiveEventUrgency.Notable
            : WGLiveEventUrgency.Quiet;
    }

    /// <summary>What sort of thing a point of interest listed by its component is.</summary>
    private WGLiveEventKind InterestKind(EntityUid uid)
    {
        if (HasComp<WGWarheadComponent>(uid) || HasComp<NukeComponent>(uid) || HasComp<WGOrdnanceBeaconComponent>(uid))
            return WGLiveEventKind.Nuclear;
        if (HasComp<SingularityComponent>(uid) || HasComp<TeslaEnergyBallComponent>(uid))
            return WGLiveEventKind.Hazard;
        if (HasComp<DragonRiftComponent>(uid) || HasComp<WGMonolithComponent>(uid) || HasComp<WGNecroticShipComponent>(uid))
            return WGLiveEventKind.Uncanny;

        return WGLiveEventKind.Other;
    }
}
