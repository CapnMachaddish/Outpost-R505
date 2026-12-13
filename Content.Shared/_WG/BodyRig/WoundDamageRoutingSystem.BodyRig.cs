using Content.Shared.Body.Part;

namespace Content.Shared._Onyx.Wounds;

public sealed partial class WoundDamageRoutingSystem
{
    /// <summary>
    /// What the weight of a custom body's limbs is multiplied by, so that together they weigh no more than a human's:
    /// spare limbs take what the others would, and nothing from the torso and head.
    /// </summary>
    private float WgLimbShare(Entity<WoundHostComponent> body)
    {
        if (!_body.WgHasCustomBody(body))
            return 1f;

        var weights = body.Comp.TargetWeights;
        var human = 2f * (weights.GetValueOrDefault(BodyPartType.Arm, 1f) + weights.GetValueOrDefault(BodyPartType.Hand, 1f)
            + weights.GetValueOrDefault(BodyPartType.Leg, 1f) + weights.GetValueOrDefault(BodyPartType.Foot, 1f));
        var own = 0f;
        foreach (var (_, part) in _body.GetBodyChildren(body))
        {
            if (IsWgLimb(part))
                own += weights.GetValueOrDefault(part.PartType, 1f);
        }

        return own > human && human > 0f ? human / own : 1f;
    }

    private static bool IsWgLimb(BodyPartComponent part)
    {
        return part.PartType is not (BodyPartType.Torso or BodyPartType.Head);
    }
}
