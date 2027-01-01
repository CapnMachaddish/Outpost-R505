using System.Collections.Generic;
using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfmed.Medical;

/// <summary>
/// Healing chemicals close wounds. Removed damage only takes HealingMultiplier (0.15) off a wound and stops once the
/// part's damage is gone, so a dose of bicaridine left the wound open. Every unit a metabolising reagent heals also
/// closes wolfmed.reagent_wound_mend severity off the worst open wounds of the healed types. Wounds no damage
/// removal closes (bleeds, incisions, stumps, fractures) and wounds that refuse treatment (a lodged round) are left.
/// The stored damage then follows the wounds: what a part's remaining wounds no longer account for comes off it at the
/// same pace, so the analyzer's doll, the body total and the wounds tab agree.
/// </summary>
public sealed partial class WolfmedReagentWoundMendSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;
    [Dependency] private WoundSystem _wounds = default!;

    /// <summary>
    /// Closes up to <paramref name="healed"/> times the mend factor of severity across the body's wounds, then takes up
    /// to as much stored damage of the healed types off the parts whose wounds no longer account for it. Returns the
    /// severity it closed.
    /// </summary>
    public FixedPoint2 Mend(EntityUid body, IReadOnlyCollection<string> types, FixedPoint2 healed,
        IReadOnlySet<TreatmentCapability> capabilities)
    {
        if (healed <= FixedPoint2.Zero || types.Count == 0 || !HasComp<WoundHostComponent>(body))
            return FixedPoint2.Zero;

        var budget = healed * _cfg.GetCVar(WolfmedCVars.ReagentWoundMend);
        if (budget <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var parts = new List<Entity<WoundableComponent>>();
        var candidates = new List<Entity<WoundComponent>>();
        foreach (var (part, _) in _body.GetBodyChildren(body))
        {
            if (!TryComp(part, out WoundableComponent? woundable) ||
                !_prototypes.TryIndex(woundable.Profile, out var profile) ||
                !profile.TreatmentCapabilities.Overlaps(capabilities))
                continue;

            parts.Add((part, woundable));
            foreach (var wound in _wounds.GetWounds((part, woundable)))
            {
                if (wound.Comp.State is not (WoundState.Open or WoundState.Stabilized) ||
                    !_prototypes.TryIndex(wound.Comp.Prototype, out var prototype) ||
                    prototype.HealingMultiplier <= 0f ||
                    !prototype.DamageTypes.Keys.Any(type => types.Contains(type.Id)))
                    continue;

                candidates.Add(wound);
            }
        }

        var remaining = budget;
        foreach (var wound in candidates.OrderByDescending(wound => wound.Comp.Severity))
        {
            if (remaining <= FixedPoint2.Zero)
                break;

            var amount = FixedPoint2.Min(remaining, wound.Comp.Severity);
            var attempt = new WoundTreatmentAttemptEvent(wound.Comp.HoldingPart, wound.Owner, amount);
            RaiseLocalEvent(wound.Comp.HoldingPart, ref attempt);
            RaiseLocalEvent(wound.Owner, ref attempt);
            if (attempt.Cancelled)
                continue;

            if (_wounds.ChangeSeverity(wound.AsNullable(), -amount))
                remaining -= amount;
        }

        Reconcile(body, parts, types, budget);
        return budget - remaining;
    }

    /// <summary>
    /// A part's stored damage of a healed type may not exceed what its wounds still account for. The excess comes off
    /// through the routing with wound healing off, up to <paramref name="budget"/> in all, so a pile no wound stands
    /// for clears at the mend's pace rather than at once.
    /// </summary>
    private void Reconcile(EntityUid body, List<Entity<WoundableComponent>> parts, IReadOnlyCollection<string> types,
        FixedPoint2 budget)
    {
        foreach (var part in parts)
        {
            if (budget <= FixedPoint2.Zero)
                break;
            // A part with no damage has none its wounds don't account for.
            if (!TryComp(part, out DamageableComponent? damageable) || damageable.TotalDamage <= FixedPoint2.Zero)
                continue;

            var excess = new DamageSpecifier();
            foreach (var type in types)
            {
                var over = damageable.Damage.DamageDict.GetValueOrDefault(type) - Accounted(part, type);
                if (over <= FixedPoint2.Zero)
                    continue;

                var amount = FixedPoint2.Min(over, budget);
                excess.DamageDict[type] = -amount;
                budget -= amount;
                if (budget <= FixedPoint2.Zero)
                    break;
            }

            if (!excess.Empty)
                _routing.TryApplyPartDamage(body, part.Owner, excess, null, ignoreResistances: true, healWounds: false);
        }
    }

    /// <summary>The damage of one type a part's wounds still stand for, in damage units. A scar stands for nothing.</summary>
    private FixedPoint2 Accounted(Entity<WoundableComponent> part, string type)
    {
        var damageType = new ProtoId<DamageTypePrototype>(type);
        var accounted = FixedPoint2.Zero;
        foreach (var wound in _wounds.GetWounds((part.Owner, part.Comp)))
        {
            if (wound.Comp.Severity <= FixedPoint2.Zero ||
                wound.Comp.State is WoundState.Healed or WoundState.Scarred ||
                HasComp<WoundScarComponent>(wound) ||
                !_prototypes.TryIndex(wound.Comp.Prototype, out var prototype) ||
                !prototype.DamageTypes.TryGetValue(damageType, out var settings) ||
                settings.SeverityMultiplier <= 0f)
                continue;

            accounted += wound.Comp.Severity / settings.SeverityMultiplier;
        }

        return accounted;
    }
}
