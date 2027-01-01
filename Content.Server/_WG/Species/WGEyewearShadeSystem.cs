using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.Species;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Inventory;

namespace Content.Server._WG.Species;

/// <summary>Lowers the light someone with a light sensitivity trait feels while dark or protective eyewear covers their eyes.</summary>
public sealed partial class WGEyewearShadeSystem : EntitySystem
{
    /// <summary>How many light levels covering eyewear takes off.</summary>
    private const int Steps = 1;

    [Dependency] private InventorySystem _inventory = default!;

    /// <summary>The light level someone feels, from the one that falls on them. Eyewear never makes a lit place dark.</summary>
    public ShadekinState Felt(EntityUid uid, ShadekinState light)
    {
        if (light <= ShadekinState.Low || !EyesCovered(uid))
            return light;

        return (ShadekinState) Math.Max((int) light - Steps, (int) ShadekinState.Low);
    }

    /// <summary>Whether something worn in the eyes slot keeps bright light out.</summary>
    private bool EyesCovered(EntityUid uid)
    {
        var worn = _inventory.GetSlotEnumerator(uid, SlotFlags.EYES);
        while (worn.NextItem(out var item))
        {
            if (Covers(item))
                return true;
        }

        return false;
    }

    /// <summary>Whether a piece of eyewear keeps bright light out, which clear glasses and plain HUDs don't.</summary>
    public bool Covers(EntityUid item)
    {
        return HasComp<WGSunglassesComponent>(item)
            || HasComp<EyeProtectionComponent>(item)
            || TryComp<FlashImmunityComponent>(item, out var immunity) && immunity.Enabled;
    }
}
