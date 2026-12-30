using Content.Shared._WG.BodyRig;
using Content.Shared.Nutrition.Components;

namespace Content.Shared.Nutrition.EntitySystems;

// A body is as hungry as its size has it.
public sealed partial class HungerSystem
{
    [Dependency] private BodyRigShapeSystem _wgShape = default!;

    /// <summary>Has a body whose size changed go hungry at its new rate from now on.</summary>
    public void WgRefreshNeeds(EntityUid uid)
    {
        if (!TryComp<HungerComponent>(uid, out var hunger)
            || !hunger.HungerThresholdDecayModifiers.TryGetValue(hunger.CurrentThreshold, out var modifier))
        {
            return;
        }

        SetAuthoritativeHungerValue((uid, hunger), GetHunger(hunger));
        hunger.ActualDecayRate = hunger.BaseDecayRate * modifier * _wgShape.Appetite(uid);
        DirtyField(uid, hunger, nameof(HungerComponent.ActualDecayRate));
    }
}
