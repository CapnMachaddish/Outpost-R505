using Content.Server.Doors.Systems;
using Content.Shared._WG.BlastDoors;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;

namespace Content.Server._WG.BlastDoors;

/// <summary>Has a <see cref="WGCrushingDoorComponent"/> door close again after a crush or a refusal, until told to open.</summary>
public sealed partial class WGCrushingDoorRetrySystem : EntitySystem
{
    [Dependency] private DoorSystem _doors = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrushingDoorComponent, DoorStateChangedEvent>(OnStateChanged);
    }

    private void OnStateChanged(Entity<WGCrushingDoorComponent> ent, ref DoorStateChangedEvent args)
    {
        switch (args.State)
        {
            case DoorState.Closing:
                ent.Comp.WantsShut = true;
                break;
            case DoorState.Closed:
                ent.Comp.WantsShut = false;
                break;
            // Letting go of someone it crushed is the only way it opens unasked.
            case DoorState.Opening when !TryComp(ent, out DoorComponent? door) || door.CurrentlyCrushing.Count == 0:
                ent.Comp.WantsShut = false;
                break;
            case DoorState.Open when ent.Comp.WantsShut:
                _doors.SetNextStateChange(ent, ent.Comp.CrushRetry);
                break;
        }
    }

    /// <summary>Has a door that was told to close, and couldn't, try again.</summary>
    public void KeepTrying(EntityUid uid)
    {
        if (!TryComp<WGCrushingDoorComponent>(uid, out var crusher)
            || !TryComp<DoorComponent>(uid, out var door)
            || door.State != DoorState.Open)
            return;

        crusher.WantsShut = true;
        _doors.SetNextStateChange(uid, crusher.BlockedRetry, door);
    }

    /// <summary>Stops a door trying to close, which leaves it open. False if it wasn't trying.</summary>
    public bool StopTrying(EntityUid uid)
    {
        if (!TryComp<WGCrushingDoorComponent>(uid, out var crusher) || !crusher.WantsShut)
            return false;

        crusher.WantsShut = false;
        // Does nothing while it is closing or crushing: it lets go by itself, and now stays open.
        _doors.SetNextStateChange(uid, null);
        // Cancelling isn't sent by itself, and a client still holding the old time would show the door closing.
        if (TryComp<DoorComponent>(uid, out var door))
            Dirty(uid, door);
        return true;
    }
}
