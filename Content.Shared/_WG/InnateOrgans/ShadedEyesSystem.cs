using Content.Shared._WG.Species;
using Content.Shared.Flash.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Content.Shared.Popups;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Raised on night vision before its action turns it on.</summary>
[ByRefEvent]
public record struct WGNightVisionAttemptEvent(EntityUid Performer, bool Cancelled = false);

/// <summary>Keeps eyes made for the dark from seeing in it through sunglasses and anything that stops flashes.</summary>
public sealed partial class ShadedEyesSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedNightVisionSystem _nightVision = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLightBlindEyesComponent, WGNightVisionAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGLightBlindEyesComponent, DidEquipEvent>(OnEquip);
    }

    private void OnAttempt(Entity<WGLightBlindEyesComponent> ent, ref WGNightVisionAttemptEvent args)
    {
        if (!IsShaded(ent, true))
            return;

        args.Cancelled = true;
        _popup.PopupClient(Loc.GetString("wg-night-eyes-shaded"), ent, args.Performer);
    }

    private void OnEquip(Entity<WGLightBlindEyesComponent> ent, ref DidEquipEvent args)
    {
        Shade(ent);
    }

    /// <summary>Turns their night vision off while they are shaded. Returns whether they are.</summary>
    public bool Shade(EntityUid body)
    {
        if (!IsShaded(body, true))
            return false;

        if (TryComp<NightVisionComponent>(body, out var vision))
            _nightVision.SetEnabled((body, vision), false);

        return true;
    }

    /// <summary>Whether anything worn over the eyes stops flashes or, if asked for, is sunglasses that stop none.</summary>
    public bool IsShaded(EntityUid body, bool sunglasses = false)
    {
        var worn = _inventory.GetSlotEnumerator(body, SlotFlags.EYES | SlotFlags.HEAD | SlotFlags.MASK);
        while (worn.NextItem(out var item))
        {
            if (TryComp<FlashImmunityComponent>(item, out var immunity) && immunity.Enabled ||
                sunglasses && HasComp<WGSunglassesComponent>(item))
                return true;
        }

        return false;
    }
}
