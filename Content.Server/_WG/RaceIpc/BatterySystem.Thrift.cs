using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._WG.RaceIpc;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.PowerCell.Components;

namespace Content.Server.Power.EntitySystems;

public sealed partial class BatterySystem
{
    /// <summary>
    /// How much of <paramref name="amount"/> goes into a battery: less for the cell of a chassis with Morpheus legs, for as
    /// long as it is in the body.
    /// </summary>
    public float WgFillAmount(EntityUid battery, float amount)
    {
        return WgChassisOf(battery) is { } body
               && TryComp<WGIpcHabitComponent>(body, out var habit)
               && habit.Active == WGIpcHabit.Thrift
            ? amount / habit.ThriftFillTime
            : amount;
    }

    /// <summary>The body whose own cell this is: in the slot of an IPC's chassis, or in the torso of a Synth.</summary>
    private EntityUid? WgChassisOf(EntityUid battery)
    {
        var holder = Transform(battery).ParentUid;
        if (TryComp<PowerCellSlotComponent>(holder, out var slot))
            return WgHolds(holder, slot.CellSlotId, battery) ? holder : null;

        return TryComp<BodyPartComponent>(holder, out var part)
               && part.Body is { } body
               && TryComp<SynthBatteryComponent>(body, out var synth)
               && WgHolds(holder, SharedBodySystem.GetOrganContainerId(synth.OrganSlot), battery)
            ? body
            : null;
    }

    private bool WgHolds(EntityUid holder, string container, EntityUid battery)
    {
        return _containers.TryGetContainer(holder, container, out var cells) && cells.Contains(battery);
    }
}
