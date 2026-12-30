using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.FuelTanks;

/// <summary>
/// Tells the shots and blasts that set a tank off from melee swings, which don't.
/// </summary>
public sealed partial class WGPunctureSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> Piercing = "Piercing";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPunctureComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
    }

    private void OnBeforeDamage(Entity<WGPunctureComponent> ent, ref BeforeDamageChangedEvent args)
    {
        ent.Comp.Punctured = args.Damage.DamageDict.GetValueOrDefault(Piercing) > FixedPoint2.Zero && !IsSwing(args.Tool);
    }

    /// <summary>
    /// Whether the tool that dealt a hit was swung. A thrown weapon isn't.
    /// </summary>
    private bool IsSwing(EntityUid? tool)
    {
        return HasComp<MeleeWeaponComponent>(tool) &&
               !HasComp<ProjectileComponent>(tool) &&
               !HasComp<ThrownItemComponent>(tool);
    }
}
