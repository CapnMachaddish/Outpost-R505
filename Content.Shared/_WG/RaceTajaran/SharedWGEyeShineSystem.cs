using Content.Shared._WG.Stealth;
using Content.Shared.Bed.Sleep;
using Content.Shared.Clothing.Components;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Overlays;

namespace Content.Shared._WG.RaceTajaran;

/// <summary>Whether a body's eyes could shine now. The client adds the light and the one looking.</summary>
public abstract partial class SharedWGEyeShineSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGCloakSystem _cloak = default!;

    private const SlotFlags Eyewear = SlotFlags.EYES | SlotFlags.HEAD | SlotFlags.MASK | SlotFlags.BALACLAVA;

    /// <summary>Night vision is on, and the eyes are open, bare and not cloaked.</summary>
    public bool EyesOpenAndBare(EntityUid uid)
    {
        return TryComp<NightVisionComponent>(uid, out var vision) && vision.Enabled
               && _mobState.IsAlive(uid)
               && !HasComp<SleepingComponent>(uid)
               && !(TryComp<EyeClosingComponent>(uid, out var lids) && lids.EyesClosed)
               && !_cloak.IsCloaked(uid)
               && !EyesCovered(uid);
    }

    /// <summary>Whether dark glasses, a visor or anything that hides the eyes is worn over them. A mask pulled down isn't.</summary>
    public bool EyesCovered(EntityUid uid)
    {
        var worn = _inventory.GetSlotEnumerator(uid, Eyewear);
        while (worn.NextItem(out var item))
        {
            if (TryComp<MaskComponent>(item, out var mask) && mask.IsToggled)
                continue;

            if (TryComp<FlashImmunityComponent>(item, out var immunity) && immunity.Enabled
                || HasComp<EyeProtectionComponent>(item)
                || TryComp<IdentityBlockerComponent>(item, out var blocker) && blocker.Enabled
                && (blocker.Coverage & IdentityBlockerCoverage.EYES) != 0)
                return true;
        }

        return false;
    }
}