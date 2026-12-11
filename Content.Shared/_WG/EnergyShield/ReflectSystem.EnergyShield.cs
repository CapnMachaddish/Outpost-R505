using Content.Shared._WG.EnergyShield;

namespace Content.Shared.Weapons.Reflect;

public sealed partial class ReflectSystem
{
    [Dependency] private WGEnergyShieldSystem _wgEnergyShield = default!;

    /// <summary>
    /// Whether the body's running energy field meets this shot first. The field sits outside everything worn or held,
    /// so nothing reflects a shot it takes; a reflector only gets the shots it lets through.
    /// </summary>
    private bool FieldMeetsShot(EntityUid user, EntityUid? shooter, EntityUid? shot)
    {
        return shot is { } tool && _wgEnergyShield.MeetsShot(user, shooter, tool);
    }
}
