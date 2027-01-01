using Content.Server.Shuttles.Components;
using Content.Shared.Shuttles.Components;

namespace Content.Server.Shuttles.Systems;

public sealed partial class DockingSystem
{
    /// <summary>
    /// Undocks a port that is being deleted, alone or with its ship, while both ends still have their transforms. The engine
    /// says nothing about the anchor of a deleted entity, so without this the other port would stay docked with an entity
    /// that is gone.
    /// </summary>
    public void WgUndockDeleted(Entity<DockingComponent> dock)
    {
        if (dock.Comp.DockedWith is not { } with)
            return;

        // Nobody is left to tell when both ends go, as when their map does.
        if (TerminatingOrDeleted(with)
            || !HasComp<DockingComponent>(with)
            || Transform(dock).GridUid is not { } grid
            || Transform(with) is not { GridUid: { } left, MapUid: { } map }
            || Terminating(map))
        {
            _pathfinding.RemovePortal(dock.Comp.PathfindHandle);
            dock.Comp.DockedWith = null;
            if (TryComp<DockingComponent>(with, out var other) && other.DockedWith == dock.Owner)
                other.DockedWith = null;
            return;
        }

        Undock(dock);

        // A ship that jumped along would wait for the deleted one for good.
        if (Terminating(grid) && TryComp<FTLComponent>(left, out var ftl) && ftl.LinkedShuttle == grid)
        {
            ftl.LinkedShuttle = null;
            Dirty(left, ftl);
        }
    }
}