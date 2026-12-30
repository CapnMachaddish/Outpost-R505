using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Temperature;

namespace Content.Server._WG.Warmth;

/// <summary>
/// Slows the cooling of a body with <see cref="WGColdToleranceComponent"/>. A body over its normal temperature still
/// cools as fast as any other, or the trait would keep a Moyo or an overheated machine hot, and so does one in a cryo pod.
/// </summary>
public sealed class WGColdToleranceSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGColdToleranceComponent, ModifyChangedTemperatureEvent>(OnModifyTemperature);
    }

    private void OnModifyTemperature(Entity<WGColdToleranceComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        if (args.TemperatureDelta >= 0f || HasComp<InsideCryoPodComponent>(ent) || IsOverNormal(ent))
            return;

        args.SlowCooling(ent.Comp.CoolingCoefficient);
    }

    private bool IsOverNormal(EntityUid body)
    {
        return TryComp(body, out TemperatureComponent? temperature) &&
               TryComp(body, out ThermalRegulatorComponent? regulator) &&
               temperature.CurrentTemperature > regulator.NormalBodyTemperature;
    }
}
