using Content.Shared._WG.Genitals.Systems;
using Content.Shared.Chemistry.Reagent;

namespace Content.Server.Body.Systems;

public sealed partial class MetabolizerSystem
{
    [Dependency] private GenitalConsentSystem _wgConsent = default!;

    /// <summary>An adult drug or drink does nothing to a body whose player hasn't Adult content on; it only leaves the body.</summary>
    private bool WgInert(EntityUid body, ReagentPrototype reagent)
    {
        return reagent.WgAdult != null && reagent.WgAdultToggle == null && !_wgConsent.CanAffect(body);
    }
}
