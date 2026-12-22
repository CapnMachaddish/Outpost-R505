using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.Client.Humanoid;

public sealed partial class HumanoidAppearanceSystem
{
    /// <summary>Whether a tail the body wears, shown or not, takes the place of other layers.</summary>
    private bool WearsReplacingTail(HumanoidAppearanceComponent humanoid)
    {
        if (!humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Tail, out var tails))
            return false;

        foreach (var tail in tails)
        {
            if (_markingManager.TryGetMarking(tail, out var prototype) && prototype.ReplacesLayers.Count > 0)
                return true;
        }

        return false;
    }
}
