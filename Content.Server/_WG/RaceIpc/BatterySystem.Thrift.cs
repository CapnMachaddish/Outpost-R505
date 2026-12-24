using Content.Shared._WG.RaceIpc;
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
        var body = Transform(battery).ParentUid;
        return TryComp<WGIpcHabitComponent>(body, out var habit)
               && habit.Active == WGIpcHabit.Thrift
               && TryComp<PowerCellSlotComponent>(body, out var slot)
               && _containers.TryGetContainer(body, slot.CellSlotId, out var cells)
               && cells.Contains(battery)
            ? amount / habit.ThriftFillTime
            : amount;
    }
}