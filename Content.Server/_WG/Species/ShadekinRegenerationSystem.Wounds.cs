using System.Linq;
using Content.Server._WG.RaceShadekin;
using Content.Server._WG.Wolfmed.Medical;
using Content.Shared._HL.Traits.Physical;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._HL.Traits.Physical;

public sealed partial class ShadekinRegenerationSystem
{
    [Dependency] private IPrototypeManager _wgPrototypes = default!;
    [Dependency] private SharedBodySystem _wgBody = default!;
    [Dependency] private WGShadekinShadeSystem _wgShade = default!;
    [Dependency] private WolfmedReagentWoundMendSystem _wgWoundMend = default!;
    [Dependency] private WoundSystem _wgWounds = default!;

    /// <summary>What the regeneration may mend: only flesh, as for Platelet Factories.</summary>
    private static readonly HashSet<TreatmentCapability> WgMendCapabilities = new() { TreatmentCapability.Biological };

    /// <summary>Whether the body has any damage or a wound that hasn't closed.</summary>
    private bool WgIsHurt(EntityUid uid, DamageableComponent damageable)
    {
        if (damageable.TotalDamage > 0)
            return true;

        foreach (var (part, _) in _wgBody.GetBodyChildren(uid))
        {
            foreach (var wound in _wgWounds.GetWounds(part))
            {
                if (wound.Comp.State is WoundState.Open or WoundState.Stabilized)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Takes the same amount off each type of damage, wounds included. Mending a wound takes the damage it stood for with
    /// it, so only what the mend left of a type's amount comes off the damage directly.
    /// </summary>
    private void WgHeal(EntityUid uid, ShadekinRegenerationComponent regen, DamageableComponent damageable, float amount)
    {
        var budget = FixedPoint2.New(amount);
        if (budget <= FixedPoint2.Zero)
            return;

        var rest = new DamageSpecifier();
        foreach (var type in WgTypesToHeal(uid, regen, damageable))
        {
            var before = damageable.Damage.DamageDict.GetValueOrDefault(type);
            _wgWoundMend.Mend(uid, new[] { type }, budget, WgMendCapabilities);

            var now = damageable.Damage.DamageDict.GetValueOrDefault(type);
            var left = FixedPoint2.Min(now, budget - (before - now));
            if (left > FixedPoint2.Zero)
                rest.DamageDict[type] = -left;
        }

        if (rest.DamageDict.Count > 0)
            _damageable.TryChangeDamage(uid, rest, true, false, damageable);
    }

    /// <summary>
    /// The types there is damage of, and one type for each open wound that has outlasted its damage. A burn stands for
    /// heat, cold and acid, and must not heal three times as fast for it.
    /// </summary>
    private List<string> WgTypesToHeal(EntityUid uid, ShadekinRegenerationComponent regen, DamageableComponent damageable)
    {
        var types = new List<string>();
        foreach (var type in regen.HealTypes)
        {
            if (damageable.Damage.DamageDict.GetValueOrDefault(type.Id) > FixedPoint2.Zero)
                types.Add(type.Id);
        }

        foreach (var (part, _) in _wgBody.GetBodyChildren(uid))
        {
            foreach (var wound in _wgWounds.GetWounds(part))
            {
                if (wound.Comp.State is not (WoundState.Open or WoundState.Stabilized) ||
                    !_wgPrototypes.TryIndex(wound.Comp.Prototype, out var prototype) ||
                    prototype.DamageTypes.Keys.Any(type => types.Contains(type.Id)))
                    continue;

                foreach (var type in regen.HealTypes)
                {
                    if (!prototype.DamageTypes.ContainsKey(type))
                        continue;

                    types.Add(type.Id);
                    break;
                }
            }
        }

        return types;
    }
}
