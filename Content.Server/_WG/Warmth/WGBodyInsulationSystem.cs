using Content.Server.Temperature.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Temperature;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Warmth;

/// <summary>
/// Vulpkanin, canine and Tajaran fur slows their cooling; upstream applied <see cref="TemperatureProtectionComponent"/> only
/// from worn clothing (#1114). Heating and other mobs are untouched.
/// </summary>
public sealed class WGBodyInsulationSystem : EntitySystem
{
    private static readonly ProtoId<SpeciesPrototype> Vulpkanin = "Vulpkanin";
    private static readonly ProtoId<SpeciesPrototype> Canine = "WGCanine";
    private static readonly ProtoId<SpeciesPrototype> Tajaran = "Tajaran";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TemperatureProtectionComponent, ModifyChangedTemperatureEvent>(OnModifyTemperature);
    }

    private void OnModifyTemperature(Entity<TemperatureProtectionComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        if (args.TemperatureDelta >= 0f ||
            !TryComp(ent, out HumanoidAppearanceComponent? humanoid) ||
            humanoid.Species != Vulpkanin && humanoid.Species != Canine && humanoid.Species != Tajaran)
            return;

        args.TemperatureDelta *= ent.Comp.CoolingCoefficient;
    }
}
