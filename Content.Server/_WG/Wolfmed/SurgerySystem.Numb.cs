using System.Linq;
using Content.Shared._WG.Wolfmed.Reagents;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Timing;

namespace Content.Server._Shitmed.Medical.Surgery;

public sealed partial class SurgerySystem
{
    [Dependency] private StatusEffectsSystem _wgStatusEffects = default!;
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>Whether numbness or strong pain relief suppresses the surgery step's scream.</summary>
    private bool WgIsNumb(EntityUid body)
    {
        if (HasComp<PainNumbnessComponent>(body) ||
            _wgStatusEffects.TryEffectsWithComp<PainNumbnessStatusEffectComponent>(body, out _))
            return true;

        // A stimulant can outrank an opiate, and sedation alone has Strong tier but zero relief.
        return TryComp(body, out WolfmedPainReliefComponent? relief) &&
               relief.Doses.Values.Any(dose => dose.Tier == WolfmedPainReliefTier.Strong &&
                                              dose.Strength > 0f && dose.Ends > _wgTiming.CurTime);
    }
}
