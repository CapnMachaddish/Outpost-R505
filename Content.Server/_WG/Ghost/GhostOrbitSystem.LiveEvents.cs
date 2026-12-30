using Content.Server._WG.GhostEvents;
using Content.Server._WG.Ordnance;
using Content.Server.Dragon;
using Content.Server.Nuke;
using Content.Server.Tesla.Components;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared._WG.Warheads;
using Content.Shared.Singularity.Components;

namespace Content.Server._WG.Ghost;

// The events the GhostEvents module has found, and how urgent the older points of interest are beside them.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private WGLiveEventSystem _live = default!;

    /// <summary>
    /// A row for each live event, named by its title. What it is about keeps its own row in its own section, so an
    /// event's target never counts as listed.
    /// </summary>
    private void AddLiveEvents(List<GhostOrbitTarget> targets, bool isAdmin)
    {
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
                StartedAt = ev.Started,
            };
            SetPlace(ref target, xform);
            targets.Add(target);
        }
    }

    /// <summary>How urgent a point of interest listed by its component is.</summary>
    private WGLiveEventUrgency InterestUrgency(EntityUid uid)
    {
        if (TryComp<WGWarheadComponent>(uid, out var warhead))
            return warhead.State == WGWarheadState.Safe ? WGLiveEventUrgency.Quiet : WGLiveEventUrgency.Urgent;

        // Both are listed only once they are armed or planted.
        if (HasComp<NukeComponent>(uid) || HasComp<WGOrdnanceBeaconComponent>(uid))
            return WGLiveEventUrgency.Urgent;

        return HasComp<SingularityComponent>(uid) || HasComp<TeslaEnergyBallComponent>(uid) || HasComp<DragonRiftComponent>(uid)
            ? WGLiveEventUrgency.Notable
            : WGLiveEventUrgency.Quiet;
    }
}
