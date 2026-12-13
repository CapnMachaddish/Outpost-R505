using Content.Shared._WG.Augments;
using Content.Shared.Humanoid;

namespace Content.Client._WG.Augments.UI;

/// <summary>
/// What each region of the creator's doll holds and where it is drawn. A region is a part of the body that holds
/// augments: a limb, the head or the chest, named by the place of its own part.
/// </summary>
public static class WGAugmentRegions
{
    /// <summary>A humanoid's regions in hit-test order: small parts before the torso they overlap.</summary>
    public static readonly WGAugmentPlace[] HitOrder =
    [
        WGAugmentSlot.LeftHand, WGAugmentSlot.RightHand, WGAugmentSlot.LeftFoot, WGAugmentSlot.RightFoot,
        WGAugmentSlot.LeftArm, WGAugmentSlot.RightArm, WGAugmentSlot.LeftLeg, WGAugmentSlot.RightLeg,
        WGAugmentSlot.Head, WGAugmentSlot.Chest,
    ];

    /// <summary>The slots picked in the region: its part, and the organs in the head or torso.</summary>
    public static WGAugmentSlot[] Slots(WGAugmentPlace region) => region.Slot switch
    {
        WGAugmentSlot.Head => [WGAugmentSlot.Head, WGAugmentSlot.Eyes],
        WGAugmentSlot.Chest =>
            [WGAugmentSlot.Chest, WGAugmentSlot.Heart, WGAugmentSlot.Lungs, WGAugmentSlot.Liver, WGAugmentSlot.Stomach],
        _ => [region.Slot],
    };

    /// <summary>The region holding a place.</summary>
    public static WGAugmentPlace Of(WGAugmentPlace place) => place.Slot switch
    {
        WGAugmentSlot.Head or WGAugmentSlot.Eyes => WGAugmentSlot.Head,
        _ when WGAugmentLayout.IsLimb(place.Slot) => place,
        _ => WGAugmentSlot.Chest,
    };

    /// <summary>Whether a humanoid has the region.</summary>
    public static bool IsHumanoid(WGAugmentPlace region) => Array.IndexOf(HitOrder, region) >= 0;

    /// <summary>The order regions are listed in: the head, the torso, then the limbs.</summary>
    public static int Order(WGAugmentPlace region) => region.Slot switch
    {
        WGAugmentSlot.Head => 0,
        WGAugmentSlot.Chest => 1,
        _ => 2 + Array.IndexOf(WGAugmentLayout.Limbs, region.Slot),
    };

    /// <summary>The humanoid layer whose sprite is the region's shape.</summary>
    public static HumanoidVisualLayers Layer(WGAugmentPlace region) => region.Slot switch
    {
        WGAugmentSlot.Head => HumanoidVisualLayers.Head,
        WGAugmentSlot.LeftArm => HumanoidVisualLayers.LArm,
        WGAugmentSlot.LeftHand => HumanoidVisualLayers.LHand,
        WGAugmentSlot.RightArm => HumanoidVisualLayers.RArm,
        WGAugmentSlot.RightHand => HumanoidVisualLayers.RHand,
        WGAugmentSlot.LeftLeg => HumanoidVisualLayers.LLeg,
        WGAugmentSlot.LeftFoot => HumanoidVisualLayers.LFoot,
        WGAugmentSlot.RightLeg => HumanoidVisualLayers.RLeg,
        WGAugmentSlot.RightFoot => HumanoidVisualLayers.RFoot,
        _ => HumanoidVisualLayers.Chest,
    };

    /// <summary>
    /// The region on a 32-pixel humanoid sprite facing south, measured from the human parts, for a part with no sprite
    /// to trace (a missing limb). The character's left is the viewer's right.
    /// </summary>
    public static UIBox2 Bounds(WGAugmentPlace region) => region.Slot switch
    {
        WGAugmentSlot.Head => new UIBox2(10, 2, 21, 10),
        WGAugmentSlot.LeftArm => new UIBox2(20, 11, 24, 18),
        WGAugmentSlot.LeftHand => new UIBox2(20, 18, 24, 22),
        WGAugmentSlot.RightArm => new UIBox2(7, 11, 11, 18),
        WGAugmentSlot.RightHand => new UIBox2(7, 18, 11, 22),
        WGAugmentSlot.LeftLeg => new UIBox2(16, 23, 21, 29),
        WGAugmentSlot.LeftFoot => new UIBox2(16, 29, 22, 32),
        WGAugmentSlot.RightLeg => new UIBox2(11, 23, 16, 29),
        WGAugmentSlot.RightFoot => new UIBox2(10, 29, 16, 32),
        _ => new UIBox2(11, 10, 20, 23),
    };
}
