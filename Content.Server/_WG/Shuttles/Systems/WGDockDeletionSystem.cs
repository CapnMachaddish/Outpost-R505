using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>Undocks a docked port when it is destroyed or its ship is deleted.</summary>
public sealed partial class WGDockDeletionSystem : EntitySystem
{
    [Dependency] private DockingSystem _docking = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DockingComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnTerminating(Entity<DockingComponent> ent, ref EntityTerminatingEvent args)
    {
        _docking.WgUndockDeleted(ent);
    }
}