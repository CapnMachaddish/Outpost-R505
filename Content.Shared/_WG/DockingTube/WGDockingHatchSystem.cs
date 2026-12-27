using Content.Shared.Doors;
using Content.Shared.Popups;

namespace Content.Shared._WG.DockingTube;

/// <summary>Keeps a docking tube's hatch shut while there is nothing but space behind it.</summary>
public sealed partial class WGDockingHatchSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDockingHatchComponent, BeforeDoorOpenedEvent>(OnBeforeOpen);
    }

    private void OnBeforeOpen(Entity<WGDockingHatchComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (!ent.Comp.Locked)
            return;

        args.Cancel();
        if (args.User is { } user)
            _popup.PopupClient(Loc.GetString("wg-docking-tube-hatch-locked"), ent, user);
    }

    /// <summary>Locks or frees the hatch. It doesn't move the door.</summary>
    public void SetLocked(EntityUid uid, bool locked)
    {
        if (!TryComp<WGDockingHatchComponent>(uid, out var hatch) || hatch.Locked == locked)
            return;

        hatch.Locked = locked;
        Dirty(uid, hatch);
    }
}
