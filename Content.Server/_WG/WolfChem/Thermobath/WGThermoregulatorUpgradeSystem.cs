using Content.Server.Construction;
using Content.Shared.Temperature.Systems;

namespace Content.Server._WG.WolfChem.Thermobath;

/// <summary>Sets an upgradeable thermoregulator's power from its installed parts.</summary>
public sealed partial class WGThermoregulatorUpgradeSystem : EntitySystem
{
    [Dependency] private ThermoregulatorSystem _thermoregulator = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGThermoregulatorUpgradeComponent, RefreshPartsEvent>(OnRefreshParts);
        SubscribeLocalEvent<WGThermoregulatorUpgradeComponent, UpgradeExamineEvent>(OnUpgradeExamine);
    }

    private void OnRefreshParts(Entity<WGThermoregulatorUpgradeComponent> ent, ref RefreshPartsEvent args)
    {
        var rating = args.PartRatings.GetValueOrDefault(ent.Comp.Part.Id, 1f);
        ent.Comp.Scalar = MathF.Pow(ent.Comp.PerRating, Math.Max(rating - 1f, 0f));
        _thermoregulator.WgSetPower(ent.Owner,
            ent.Comp.BaseHeatingPower * ent.Comp.Scalar,
            ent.Comp.BaseCoolingPower * ent.Comp.Scalar);
    }

    private void OnUpgradeExamine(Entity<WGThermoregulatorUpgradeComponent> ent, ref UpgradeExamineEvent args)
    {
        args.AddPercentageUpgrade("wg-thermoregulator-upgrade-power", ent.Comp.Scalar);
    }
}
