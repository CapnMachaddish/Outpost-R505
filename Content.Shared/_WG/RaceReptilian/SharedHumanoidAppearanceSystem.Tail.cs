using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid.Markings;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    /// The tail marking a body wears, whether or not clothing covers it. None for a tail its player has hidden, or on a
    /// custom body, which draws none of its species' markings.
    /// </summary>
    public bool TryGetTail(HumanoidAppearanceComponent humanoid,
        [NotNullWhen(true)] out Marking? tail,
        [NotNullWhen(true)] out MarkingPrototype? prototype)
    {
        tail = null;
        prototype = null;
        if (humanoid.BodyRig != null && BodyRigRules.HidesLayer(HumanoidVisualLayers.Tail) ||
            !humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Tail, out var worn))
            return false;

        foreach (var marking in worn)
        {
            if (!marking.Visible || !_markingManager.TryGetMarking(marking, out var found))
                continue;

            tail = marking;
            prototype = found;
            return true;
        }

        return false;
    }
}
