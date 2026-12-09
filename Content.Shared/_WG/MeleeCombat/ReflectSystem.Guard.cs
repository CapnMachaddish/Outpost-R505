using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Blocking.Components;
using Content.Shared.Damage;

namespace Content.Shared.Weapons.Reflect;

public sealed partial class ReflectSystem
{
    [Dependency] private WGMeleeCombatSystem _wgMeleeCombat = default!;

    /// <summary>
    /// Whether a held reflector can turn a shot from <paramref name="from"/>: a hand shield only while raised in a guard
    /// facing it; anything else, such as an energy sword, as before.
    /// </summary>
    private bool HeldReflects(EntityUid user, EntityUid item, Vector2? from)
    {
        return !TryComp<BlockingComponent>(item, out var blocking) || blocking.IsClothing ||
               _wgMeleeCombat.ShieldCovers(user, item, from);
    }

    /// <summary>The guard pays for a shot its shield turned, as for one the shield took.</summary>
    private void PayForReflect(EntityUid user, EntityUid reflector, DamageSpecifier? damage, EntityUid? shooter)
    {
        if (damage != null && TryComp<BlockingComponent>(reflector, out var blocking) && !blocking.IsClothing)
            _wgMeleeCombat.TryShieldTake(user, reflector, damage.GetTotal().Float(), shooter);
    }
}
