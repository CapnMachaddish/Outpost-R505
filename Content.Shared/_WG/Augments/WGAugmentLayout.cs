using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Part;

namespace Content.Shared._WG.Augments;

/// <summary>Where augments go on a custom body: the part that is the limb of each place.</summary>
public static class WGAugmentLayout
{
    /// <summary>The slots of limbs, of which a custom body can have several or none.</summary>
    public static readonly WGAugmentSlot[] Limbs =
    [
        WGAugmentSlot.LeftArm, WGAugmentSlot.RightArm, WGAugmentSlot.LeftHand, WGAugmentSlot.RightHand,
        WGAugmentSlot.LeftLeg, WGAugmentSlot.RightLeg, WGAugmentSlot.LeftFoot, WGAugmentSlot.RightFoot,
        WGAugmentSlot.Tail, WGAugmentSlot.Segment,
    ];

    public static bool IsLimb(WGAugmentSlot slot) => Limbs.Contains(slot);

    /// <summary>The type and side of the limbs in a slot, or null for the head, the torso and organs.</summary>
    public static (BodyPartType Type, BodyPartSymmetry Side)? Limb(WGAugmentSlot slot) => slot switch
    {
        WGAugmentSlot.LeftArm => (BodyPartType.Arm, BodyPartSymmetry.Left),
        WGAugmentSlot.RightArm => (BodyPartType.Arm, BodyPartSymmetry.Right),
        WGAugmentSlot.LeftLeg => (BodyPartType.Leg, BodyPartSymmetry.Left),
        WGAugmentSlot.RightLeg => (BodyPartType.Leg, BodyPartSymmetry.Right),
        WGAugmentSlot.LeftHand => (BodyPartType.Hand, BodyPartSymmetry.Left),
        WGAugmentSlot.RightHand => (BodyPartType.Hand, BodyPartSymmetry.Right),
        WGAugmentSlot.LeftFoot => (BodyPartType.Foot, BodyPartSymmetry.Left),
        WGAugmentSlot.RightFoot => (BodyPartType.Foot, BodyPartSymmetry.Right),
        WGAugmentSlot.Tail => (BodyPartType.Tail, BodyPartSymmetry.None),
        WGAugmentSlot.Segment => (BodyPartType.Segment, BodyPartSymmetry.None),
        _ => null,
    };

    /// <summary>The slot of the limbs of a type and side, or null for other parts.</summary>
    public static WGAugmentSlot? SlotOf(BodyPartType type, BodyPartSymmetry side)
    {
        foreach (var slot in Limbs)
        {
            if (Limb(slot) == (type, side))
                return slot;
        }

        return null;
    }

    /// <summary>The part of a custom body at each place, the head and the torso among them.</summary>
    public static Dictionary<WGAugmentPlace, int> Parts(BodyRigData rig)
    {
        var parts = new Dictionary<WGAugmentPlace, int>();
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (rig.Parts[i].Kind == BodyRigKind.Head)
                parts.TryAdd(WGAugmentSlot.Head, i);
            else if (rig.Parts[i].Kind == BodyRigKind.Torso)
                parts.TryAdd(WGAugmentSlot.Chest, i);
        }

        foreach (var slot in Limbs)
        {
            var (type, side) = Limb(slot)!.Value;
            var limbs = BodyRigRules.Limbs(rig, type, side);
            for (var i = 0; i < limbs.Count; i++)
            {
                parts[new WGAugmentPlace(slot, (byte) i)] = limbs[i];
            }
        }

        return parts;
    }

    /// <summary>How many parts of a custom body hold items beyond a human's two.</summary>
    public static int SpareHands(BodyRigData rig)
    {
        return Math.Max(0, BodyRigRules.Count(rig, BodyRigAbility.Holds) - BodyRigRules.HumanHands);
    }

    /// <summary>The arm or leg a hand or foot is drawn on, which it comes with unless picked on its own.</summary>
    public static WGAugmentPlace? Above(BodyRigData rig, Dictionary<WGAugmentPlace, int> parts, WGAugmentPlace place)
    {
        if (WGAugmentRules.LimbAbove(place.Slot) is not { } above || !parts.TryGetValue(place, out var part))
            return null;

        var bearer = BodyRigRules.Bearer(rig, part);
        foreach (var (at, limb) in parts)
        {
            if (limb == bearer && at.Slot == above)
                return at;
        }

        return null;
    }
}
