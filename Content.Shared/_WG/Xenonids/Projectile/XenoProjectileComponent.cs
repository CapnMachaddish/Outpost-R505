using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Projectile;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoProjectileSystem))]
public sealed partial class XenoProjectileComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool DeleteOnFriendlyXeno;

    /// <summary>Area projectiles spare wild xenos and unclaimed hive structures.</summary>
    [DataField, AutoNetworkedField]
    public bool AreaAttack;

    /// <summary>Direct impact damage against objects, independent of the projectile's effects on mobs.</summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier? StructureDamage;
}
