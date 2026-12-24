using Content.Server._WG.BloodChemistry;
using Content.Server._WG.RaceShadekin.DuskLamp;
using Content.Shared._Starlight.NullSpace;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.RaceShadekin.ShadeHood;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceShadekin;

/// <summary>What the Shadekin's own light check asks for: how bright a place feels to one beyond what the lamps add up to.</summary>
public sealed partial class WGShadekinShadeSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGBloodChemistrySystem _blood = default!;
    [Dependency] private WGDuskLampSystem _dusk = default!;

    /// <summary>
    /// The light level a Shadekin feels, from the one the lamps around it give. Open daylight is Annoying at least, and a
    /// shade hood takes two steps off, a sunhat or an umbrella one, and only the best of them counts. None makes a lit place
    /// dark: under a lamp nothing heals.
    /// </summary>
    public ShadekinState Felt(EntityUid uid, ShadekinState lamps)
    {
        // No daylight reaches NullSpace.
        var light = lamps < ShadekinState.Annoying && !HasComp<NullSpaceComponent>(uid) && _blood.Daylit(uid) ? ShadekinState.Annoying : lamps;
        if (light <= ShadekinState.Low)
            return light;

        var steps = EyesCovered(uid) ? 2 : Shaded(uid) ? 1 : 0;
        return (ShadekinState) Math.Max((int) light - steps, (int) ShadekinState.Low);
    }

    /// <summary>Whether a shade hood is up over the eyes, which ends every kind of night vision they have.</summary>
    public bool EyesCovered(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "head", out var hood) && HasComp<WGShadeHoodComponent>(hood);
    }

    /// <summary>Whether a wide hat on the head or an umbrella in hand keeps the light off. Neither covers the eyes.</summary>
    public bool Shaded(Entity<WGSunShadeComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (_inventory.TryGetSlotEntity(ent, "head", out var hat) && Listed(hat.Value, ent.Comp.Hats))
            return true;

        foreach (var item in _hands.EnumerateHeld(ent))
        {
            if (Listed(item, ent.Comp.Held))
                return true;
        }

        return false;
    }

    private bool Listed(EntityUid item, HashSet<EntProtoId> list)
    {
        return Prototype(item) is { } proto && list.Contains(proto.ID);
    }

    /// <summary>
    /// Whether someone is inside a locker, a cryo pod or any other closed container. It is dark in there, but it isn't the
    /// dark: it heals nothing and gives no charges.
    /// </summary>
    public bool ShutIn(EntityUid uid)
    {
        return _containers.IsEntityOrParentInContainer(uid);
    }

    /// <summary>What a dusk lamp counts as wherever it reaches, instead of its light being added up, or null for any other light.</summary>
    public float? DuskExposure(EntityUid light)
    {
        return _dusk.Exposure(light);
    }
}
