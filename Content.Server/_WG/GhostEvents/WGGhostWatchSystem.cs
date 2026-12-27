using Content.Server._WG.Ghost;
using Content.Server.Administration.Managers;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Follower;
using Content.Shared.Ghost;

namespace Content.Server._WG.GhostEvents;

/// <summary>Tells the auto-observers what is going on. Where they go is their own client's business.</summary>
public sealed partial class WGGhostWatchSystem : EntitySystem
{
    [Dependency] private GhostOrbitSystem _orbit = default!;
    [Dependency] private IAdminManager _admin = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGhostWatchRequestEvent>(OnRequest);
        SubscribeLocalEvent<GhostComponent, WGFollowCarryOverEvent>(OnCarryOver);
        SubscribeLocalEvent<WGFollowedBodiesComponent, StartedFollowingEntityEvent>(OnFollow);
    }

    /// <summary>What a ghost follows changes its body, and takes the ghost along.</summary>
    private void OnCarryOver(Entity<GhostComponent> ent, ref WGFollowCarryOverEvent args)
    {
        var comp = EnsureComp<WGFollowedBodiesComponent>(ent);
        var (before, now) = (GetNetEntity(args.OldBody), GetNetEntity(args.NewBody));
        if (!comp.Bodies.Contains(before))
            comp.Bodies.Add(before);

        // Turned back, it has a body again that it had before.
        comp.Bodies.Remove(now);
        comp.Bodies.Add(now);
        Dirty(ent, comp);
    }

    private void OnFollow(Entity<WGFollowedBodiesComponent> ent, ref StartedFollowingEntityEvent args)
    {
        if (ent.Comp.Bodies.Count == 0 || ent.Comp.Bodies[^1] == GetNetEntity(args.Following))
            return;

        ent.Comp.Bodies.Clear();
        Dirty(ent);
    }

    private void OnRequest(WGGhostWatchRequestEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { Valid: true } viewer && HasComp<GhostComponent>(viewer))
            RaiseNetworkEvent(new WGGhostWatchEventsEvent(_orbit.WatchRows(_admin.IsAdmin(viewer))), args.SenderSession.Channel);
    }
}
