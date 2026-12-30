using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;
using Robust.Shared.Map;

namespace Content.Shared._WG.Caverns;

/// <summary>Where cavern stairs may be built: on a cavern floor, under ground the server finds it can open.</summary>
public abstract partial class SharedWGCavernStairsSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCavernCrossingComponent, ComponentStartup>((uid, _, _) => _blocker.UpdateCanMove(uid));
        SubscribeLocalEvent<WGCavernCrossingComponent, ComponentShutdown>((uid, _, _) => _blocker.UpdateCanMove(uid));
        SubscribeLocalEvent<WGCavernCrossingComponent, UpdateCanMoveEvent>(OnCanMove);
    }

    private void OnCanMove(Entity<WGCavernCrossingComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    /// <summary>Clients wait for the authoritative map change instead of predicting an instant crossing.</summary>
    public virtual bool WaitForCrossing(EntityUid walker, EntityUid source, EntityUid destination, int direction) => true;

    /// <summary>Whether stairs facing a direction may be built at a location; a client knows only that it is a cavern.</summary>
    public virtual bool CanBuild(EntityUid user, EntityCoordinates location, Direction direction)
    {
        return HasComp<WGCavernLayerComponent>(_xform.GetMap(location));
    }

    /// <summary>Whether a tile is on either landing of a cavern opening. Only the server tracks the holes.</summary>
    public virtual bool IsNearOpening(EntityUid grid, Vector2i tile) => false;

    /// <summary>The ground tile at the top of stairs facing a direction: the one beside the hole they come up through.</summary>
    public static Vector2i ExitOf(Vector2i index, Direction direction)
    {
        return index - direction.ToIntVec();
    }
}
