using Content.Shared._WG.Xenonids.Wild;

namespace Content.Shared._WG.Xenonids;

public sealed partial class XenoSystem
{
    /// <summary>Hive area attacks spare wild xenos, including when a projectile or cloud carries the hive.</summary>
    public bool SparesWild(EntityUid source, EntityUid target)
    {
        return HasComp<WGXenoWildComponent>(target) && _hive.HasHive(source);
    }

    /// <summary><see cref="CanAbilityAttackTarget"/> for an ability that hits everyone in an area.</summary>
    public bool CanAreaAttackTarget(EntityUid xeno, EntityUid target, bool canAttackBarricades = false, bool canAttackWindows = false)
    {
        return !SparesWild(xeno, target) && CanAbilityAttackTarget(xeno, target, canAttackBarricades, canAttackWindows);
    }
}
