using Content.Shared.Doors;

namespace Content.Shared._WG.RaceOni.HoldDoor;

/// <summary>Keeps a held door from shutting, on the client too, so it doesn't guess wrong.</summary>
public sealed partial class WGHeldDoorSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeldDoorComponent, BeforeDoorClosedEvent>(OnBeforeClosed);
    }

    private void OnBeforeClosed(Entity<WGHeldDoorComponent> ent, ref BeforeDoorClosedEvent args)
    {
        args.Cancel();
        ent.Comp.ComesDown = true;
    }
}
