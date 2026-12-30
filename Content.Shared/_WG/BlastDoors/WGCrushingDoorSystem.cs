using Content.Shared.Doors;
using Content.Shared.Doors.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;

namespace Content.Shared._WG.BlastDoors;

/// <summary>Lets a <see cref="WGCrushingDoorComponent"/> door close while a living body is in its way.</summary>
public sealed partial class WGCrushingDoorSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoorSystem _doors = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrushingDoorComponent, BeforeDoorClosedEvent>(OnBeforeClosed);
    }

    private void OnBeforeClosed(Entity<WGCrushingDoorComponent> ent, ref BeforeDoorClosedEvent args)
    {
        if (!args.PerformCollisionCheck)
            return;

        foreach (var blocker in _doors.GetColliding(ent))
        {
            if (!HasComp<MobStateComponent>(blocker) || _mobState.IsDead(blocker))
                continue;

            args.PerformCollisionCheck = false;
            return;
        }
    }
}
