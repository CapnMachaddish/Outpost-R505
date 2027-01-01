using Content.Server._WG.HeldBreath;
using Content.Server.Body.Components;
using Content.Server.EntityEffects.EffectConditions;
using Content.Server.EntityEffects.Effects;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;

namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    [Dependency] private WGHeldBreathSystem _wgHeldBreath = default!;

    /// <summary>Whether a held breath covers this cycle. Where the body breathes from what it holds, it counts as a good breath.</summary>
    private bool WgHeldAir(EntityUid uid, RespiratorComponent respirator)
    {
        if (!TryComp<WGHeldBreathComponent>(uid, out var breath) || !_wgHeldBreath.IsHolding(uid))
            return false;

        if (!breath.Breathes)
            return true;

        respirator.Saturation = respirator.MaxSaturation;
        StopSuffocation((uid, respirator));
        respirator.SuffocationCycles = 0;
        return true;
    }

    /// <summary>
    /// Whether one breath of this gas feeds the body and does it no harm. Unlike <see cref="CanMetabolizeGas"/>, which counts
    /// all the gas it is given, it lets pass what is too little to hurt, such as the carbon dioxide everyone breathes out.
    /// </summary>
    public bool WgIsGoodBreath(Entity<RespiratorComponent?> ent, GasMixture gas)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var organs = _bodySystem.GetBodyOrganEntityComps<LungComponent>((ent, null));
        if (organs.Count == 0)
            return false;

        // One lung's share of one breath out of the room, as Inhale takes it.
        gas = new GasMixture(gas);
        gas.Multiply(MathF.Min(1f, Atmospherics.BreathVolume / gas.Volume) / organs.Count);
        var solution = _lungSystem.GasToReagent(gas);

        var saturation = 0f;
        foreach (var organ in organs)
        {
            if (!TryComp<MetabolizerComponent>(organ.Owner, out var metabolizer) || metabolizer.MetabolismGroups == null)
                continue;

            foreach (var (id, quantity) in solution.Contents)
            {
                if (_protoMan.Index<ReagentPrototype>(id.Prototype).Metabolisms is not { } metabolisms
                    || !metabolisms.TryGetValue(GasId, out var entry))
                    continue;

                foreach (var effect in entry.Effects)
                {
                    if (!WgActsOn(effect, organ.Owner, solution, id.Prototype))
                        continue;

                    if (effect is HealthChange health && health.Damage.AnyPositive())
                        return false;

                    if (effect is Oxygenate oxygen)
                        saturation += oxygen.Factor * quantity.Float();
                }
            }
        }

        return saturation > ent.Comp.UpdateInterval.TotalSeconds;
    }

    /// <summary>Whether an effect of this reagent works on this lung, given everything in the breath.</summary>
    private bool WgActsOn(EntityEffect effect, EntityUid lung, Solution breath, string reagent)
    {
        if (effect.Conditions == null)
            return true;

        foreach (var condition in effect.Conditions)
        {
            if (condition is OrganType organ && !organ.Condition(lung, EntityManager))
                return false;

            if (condition is not ReagentThreshold threshold)
                continue;

            var quantity = breath.GetEffectiveQuantity(threshold.Reagent ?? reagent);
            if (quantity < threshold.Min || quantity > threshold.Max)
                return false;
        }

        return true;
    }
}
