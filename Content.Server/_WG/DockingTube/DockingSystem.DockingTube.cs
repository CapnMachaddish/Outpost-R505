using Content.Server._WG.DockingTube;
using Content.Server.Shuttles.Components;

namespace Content.Server.Shuttles.Systems;

public sealed partial class DockingSystem
{
    /// <summary>Takes docking tubes out of a list of ports. Autopilots, NPC pilots and jumps never dock with one.</summary>
    private void WgLeaveOutTubes(List<Entity<DockingComponent>> docks)
    {
        docks.RemoveAll(dock => HasComp<WGDockingTubePartComponent>(dock));
    }
}
