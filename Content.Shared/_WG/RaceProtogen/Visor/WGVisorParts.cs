using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>The part of a custom body that is its visor, and what that body lets cover it.</summary>
public static class WGVisorParts
{
    /// <summary>The part that is the visor, or -1.</summary>
    public static int Find(BodyRigData rig)
    {
        return rig.Parts.FindIndex(part => part.Visor);
    }

    /// <summary>Whether a part can be a visor. A decoration is, as it goes with whatever it is on and does nothing else.</summary>
    public static bool CanBe(BodyRigPart part)
    {
        return part.Kind == BodyRigKind.None;
    }

    /// <summary>What is wrong with a body's visor, as a Fluent id, or null.</summary>
    /// <param name="fault">The part at fault, or -1.</param>
    public static string? Fault(BodyRigData rig, out int fault)
    {
        fault = rig.Parts.FindLastIndex(part => part.Visor);
        if (fault < 0)
            return null;

        if (Find(rig) != fault)
            return "wg-body-rig-error-visors";

        if (!CanBe(rig.Parts[fault]))
            return "wg-body-rig-error-visor-kind";

        fault = -1;
        return null;
    }

    /// <summary>Makes a part the only visor of a body, or takes it off.</summary>
    public static void Set(BodyRigData rig, int index, bool on)
    {
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            rig.Parts[i].Visor = on && i == index && CanBe(rig.Parts[i]);
        }
    }

    /// <summary>
    /// Whether what is worn on the head goes over the visor: it is on the head, or the body draws none and wears masks on
    /// its torso.
    /// </summary>
    public static bool IsOnFace(BodyRigData rig, int part)
    {
        var head = rig.Parts.FindIndex(other => other.Kind == BodyRigKind.Head);
        return head < 0 || BodyRigLoops.IsUnder(rig, part, head);
    }

    /// <summary>
    /// Whether masks or headgear cover the visor of a custom body. What the body draws nowhere covers nothing, and neither
    /// does headgear on a visor that is elsewhere.
    /// </summary>
    /// <param name="coveredBy">Where something has to be worn to cover it.</param>
    public static bool IsUnderHeadgear(BodyRigData rig, int part, HumanoidAppearanceComponent humanoid, SlotFlags coveredBy)
    {
        if (!humanoid.HiddenLayers.TryGetValue(HumanoidVisualLayers.Snout, out var slots) || !IsOnFace(rig, part))
            return false;

        var unseen = SlotFlags.NONE;
        if (rig.GetAnchor(BodyRigAnchorSlot.Head)?.Hidden == true)
            unseen |= SlotFlags.HEAD;
        if (rig.GetAnchor(BodyRigAnchorSlot.Mask)?.Hidden == true)
            unseen |= SlotFlags.MASK;

        return (slots & coveredBy & ~unseen) != SlotFlags.NONE;
    }

    /// <summary>Whether a garment in a slot is drawn over the visor, as it is over the limb a part under clothing lies on.</summary>
    public static bool IsUnderGarment(BodyRigData rig, int part, string slot)
    {
        var index = BodyRigRules.WarpedIndex(slot);
        if (index < 0 || rig.Parts[part].Depth[0] != BodyRigDepth.Body)
            return false;

        var wear = rig.Parts[part].Wears[index];
        if (wear == BodyRigWear.Under)
            wear = BodyRigRules.Bearer(rig, part) is var bearer and >= 0 ? rig.Parts[bearer].Wears[index] : BodyRigWear.None;

        return wear is not (BodyRigWear.None or BodyRigWear.Under) && BodyRigRules.Covers(index, wear);
    }
}
