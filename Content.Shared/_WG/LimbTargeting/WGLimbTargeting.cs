using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Part;

namespace Content.Shared._WG.LimbTargeting;

/// <summary>Which zones can hold several limbs, shared so the doll offers what the server accepts.</summary>
public static class WGLimbTargeting
{
    /// <summary>The most limbs of one zone that can be told apart; further ones are hit only by aiming at any.</summary>
    public const byte MaxLimb = 4;

    /// <summary>Whether a zone can hold several limbs. The groin holds the tails and segments.</summary>
    public static bool HasLimbs(TargetBodyPart zone)
    {
        return zone is not (TargetBodyPart.Head or TargetBodyPart.Torso);
    }

    /// <summary>The choice after this one: any, then each limb by number, then any again.</summary>
    public static byte Next(byte limb)
    {
        return limb >= MaxLimb ? (byte) 0 : (byte) (limb + 1);
    }

    /// <summary>The zone a limb with none of its own is hit in.</summary>
    public static TargetBodyPart? ExtraZone(BodyPartType type)
    {
        return type is BodyPartType.Tail or BodyPartType.Segment ? TargetBodyPart.Groin : null;
    }
}
