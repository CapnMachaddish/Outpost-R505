using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;

namespace Content.Shared._Onyx.Wounds;

// What the injuries of a custom body's parts slow: whatever carries it, and whatever holds the item it works with.
public sealed partial class FractureEffectSystem
{
    /// <summary>Whether a part slows the body when hurt.</summary>
    private bool WgMoves(Entity<WoundHostComponent> body, EntityUid part, BodyPartComponent comp)
    {
        return body.Comp.MobilityParts.Contains(comp.PartType)
               || TryComp(body, out BodyComponent? bodyComp) && SharedBodySystem.WgIsMover(bodyComp, part);
    }

    /// <summary>How much an injury of a part counts: as a leg's or an arm's, for what serves as one.</summary>
    private static float WgScale(WoundHostComponent host, BodyPartType type, EffectKind kind)
    {
        if (kind == EffectKind.Mobility && !host.MobilityParts.Contains(type))
            type = BodyPartType.Leg;
        else if (kind == EffectKind.Manipulation && !host.ManipulationParts.Contains(type))
            type = BodyPartType.Arm;

        return host.PartEffectScales.GetValueOrDefault(type, 1f);
    }

    /// <summary>
    /// Slows a custom body's work by the injuries of the part that holds the item and of the limbs that part hangs
    /// from. False if no part of it holds it.
    /// </summary>
    private bool WgTryGetMultiplier(Entity<WoundHostComponent> body, ref GetManipulationDurationMultiplierEvent args)
    {
        if (!TryComp(body, out BodyComponent? bodyComp) || !TryComp(body, out HandsComponent? hands))
            return false;

        Hand? hand;
        if (args.Used is not { } used)
            hand = _hands.GetActiveHand((body, hands));
        else if (!_hands.IsHolding(body, used, out hand, hands))
            return false;

        if (hand == null || _body.WgPartOf((body, bodyComp), hand.Name) is not { } holder)
            return false;

        for (EntityUid? next = holder; next is { } part; next = _body.GetParentPartOrNull(part))
        {
            if (!TryComp(part, out BodyPartComponent? comp)
                || part != holder && comp.PartType is (BodyPartType.Torso or BodyPartType.Head or BodyPartType.Segment))
            {
                break;
            }

            if (!TryComp(part, out WoundableComponent? woundable))
                continue;

            var (modifier, scale, treatment) = GetEffect((part, woundable), body.Comp, comp, EffectKind.Manipulation);
            args.Multiplier *= 1f + (modifier - 1f) * scale * treatment;
        }

        return true;
    }
}
