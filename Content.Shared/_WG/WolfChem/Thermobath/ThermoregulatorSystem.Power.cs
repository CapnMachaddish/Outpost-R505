using Content.Shared.Temperature.Components;

namespace Content.Shared.Temperature.Systems;

public sealed partial class ThermoregulatorSystem
{
    /// <summary>Sets the heating and cooling power, in watts.</summary>
    public void WgSetPower(Entity<ThermoregulatorComponent?> ent, float heating, float cooling)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.HeatingPower = heating;
        ent.Comp.CoolingPower = cooling;
        DirtyField(ent, nameof(ThermoregulatorComponent.HeatingPower));
        DirtyField(ent, nameof(ThermoregulatorComponent.CoolingPower));
    }
}
