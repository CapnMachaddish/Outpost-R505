using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Audio;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    /// Whether a marking the body shows takes the place of one of its layers. One that is hidden, as a tail is in a
    /// hardsuit, gives the layer back.
    /// </summary>
    public bool MarkingReplaces(HumanoidAppearanceComponent humanoid, HumanoidVisualLayers layer)
    {
        foreach (var marking in ShownTails(humanoid))
        {
            if (marking.ReplacesLayers.Contains(layer))
                return true;
        }

        return false;
    }

    /// <summary>The sound a body's shown markings give its steps, if any.</summary>
    public bool TryGetMarkingFootsteps(EntityUid uid, [NotNullWhen(true)] out SoundSpecifier? sound)
    {
        sound = null;
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return false;

        foreach (var marking in ShownTails(humanoid))
        {
            if (marking.Footsteps == null)
                continue;

            sound = marking.Footsteps;
            return true;
        }

        return false;
    }

    /// <summary>The tail markings a body shows: only tails stand in for legs. A custom body draws none of its species' markings.</summary>
    private IEnumerable<MarkingPrototype> ShownTails(HumanoidAppearanceComponent humanoid)
    {
        if (humanoid.BodyRig != null && BodyRigRules.HidesLayer(HumanoidVisualLayers.Tail)
            || !humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Tail, out var tails))
            yield break;

        foreach (var tail in tails)
        {
            if (tail.Visible
                && _markingManager.TryGetMarking(tail, out var prototype)
                && !humanoid.HiddenLayers.ContainsKey(prototype.BodyPart)
                && !humanoid.PermanentlyHidden.Contains(prototype.BodyPart))
                yield return prototype;
        }
    }
}
