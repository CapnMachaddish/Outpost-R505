using Content.Shared._WG.Xenonids.Wild;

namespace Content.Shared._WG.Xenonids;

public sealed partial class XenoSystem
{
    /// <summary>
    /// Whether an attack aimed at nobody in particular passes over the target: a hive's xeno spares the wild ones, which
    /// leave hives alone. An attack aimed at one still lands.
    /// </summary>
    public bool SparesWild(EntityUid xeno, EntityUid target)
    {
        return HasComp<WGXenoWildComponent>(target) && HasComp<XenoComponent>(xeno) && _hive.HasHive(xeno);
    }

    /// <summary><see cref="CanAbilityAttackTarget"/> for an ability that hits everyone in an area.</summary>
    public bool CanAreaAttackTarget(EntityUid xeno, EntityUid target, bool canAttackBarricades = false, bool canAttackWindows = false)
    {
        return !SparesWild(xeno, target) && CanAbilityAttackTarget(xeno, target, canAttackBarricades, canAttackWindows);
    }
}
