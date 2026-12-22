using System.Diagnostics.CodeAnalysis;
using Content.Server._HL.Silicons.Synths.Battery;
using Content.Shared.Inventory;
using Content.Shared.Power.Components;

namespace Content.Server.Power.EntitySystems;

/// <summary>
/// Lets a charger find a synth's cell, which sits in an organ slot rather than a power cell slot, and charge the
/// suit they wear along with it.
/// </summary>
public sealed partial class ChargerSystem
{
    [Dependency] private SynthBatterySystem _wgSynthBattery = default!;

    /// <summary>The cell in a synth's battery organ slot, if the entity is a synth with one.</summary>
    private bool WgTryGetSynthBattery(EntityUid uid,
        [NotNullWhen(true)] out EntityUid? batteryUid,
        [NotNullWhen(true)] out BatteryComponent? component)
    {
        batteryUid = null;
        component = null;
        if (!_wgSynthBattery.TryGetBattery(uid, out var battery))
            return false;

        batteryUid = battery.Value.Owner;
        component = battery.Value.Comp;
        return true;
    }

    /// <summary>The battery of a suit someone wears, when it isn't the one the charger already picked for them.</summary>
    private bool WgTryGetWornBattery(EntityUid uid, EntityUid picked, [NotNullWhen(true)] out EntityUid? worn)
    {
        worn = null;
        if (!TryComp<InventoryComponent>(uid, out var inventory))
            return false;

        var ev = new FindInventoryBatteryEvent();
        _inventorySystem.RelayEvent((uid, inventory), ref ev);
        if (ev.FoundBattery is not { } battery || battery.Owner == picked)
            return false;

        worn = battery.Owner;
        return true;
    }
}
