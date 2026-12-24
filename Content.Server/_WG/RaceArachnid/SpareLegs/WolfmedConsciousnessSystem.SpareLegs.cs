using Content.Shared._WG.RaceArachnid.SpareLegs;

namespace Content.Server._WG.Wolfmed.Consciousness;

public sealed partial class WolfmedConsciousnessSystem
{
    /// <summary>
    /// Whether nothing a body walks on works any more: every leg, or whatever else carries a custom body, is lost, switched
    /// off or disabled by its wounds. False for a body that needs no legs.
    /// </summary>
    public bool WgLegsGone(EntityUid body)
    {
        return LegsGone(body);
    }

    /// <summary>Whether a body without legs is up on its back limbs, so that the lost legs don't put it down.</summary>
    private bool WgOnSpareLegs(EntityUid body)
    {
        return HasComp<WGOnSpareLegsComponent>(body);
    }
}
