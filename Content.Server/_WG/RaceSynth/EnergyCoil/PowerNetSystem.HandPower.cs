using Content.Server.Power.Components;
using Content.Shared.Power;

namespace Content.Server.Power.EntitySystems;

public sealed partial class PowerNetSystem
{
    /// <summary>
    /// Runs one machine on a Synth's coil, or lets it go, at once and not at the next power update. The machine only counts
    /// as powered: nothing is supplied to the grid it is on, and it goes on asking that grid for its load.
    /// </summary>
    public void WgSetHandPowered(Entity<ApcPowerReceiverComponent> machine, bool on)
    {
        if (machine.Comp.WgHandPowered == on)
            return;

        machine.Comp.WgHandPowered = on;
        if (TerminatingOrDeleted(machine))
            return;

        var powered = IsPoweredCalculate(machine.Comp);
        if (machine.Comp.Powered == powered)
            return;

        machine.Comp.Powered = powered;
        Dirty(machine.Owner, machine.Comp);
        var ev = new PowerChangedEvent(powered, machine.Comp.NetworkLoad.ReceivingPower);
        RaiseLocalEvent(machine, ref ev);
    }

    /// <summary>Whether the grid gives a machine all the power it asks for.</summary>
    public static bool WgHasGridPower(ApcPowerReceiverComponent machine) =>
        machine.Load > 0f && MathHelper.CloseToPercent(machine.NetworkLoad.ReceivingPower, machine.Load);
}