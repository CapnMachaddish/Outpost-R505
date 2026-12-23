using Content.Server._WG.HeldBreath;
using Content.Server.Body.Components;

namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    [Dependency] private WGHeldBreathSystem _wgHeldBreath = default!;

    /// <summary>Whether a held breath covers this cycle. Where the body breathes from what it holds, it counts as a good breath.</summary>
    private bool WgHeldAir(EntityUid uid, RespiratorComponent respirator)
    {
        if (!TryComp<WGHeldBreathComponent>(uid, out var breath) || !_wgHeldBreath.IsHolding(uid))
            return false;

        if (!breath.Breathes)
            return true;

        respirator.Saturation = respirator.MaxSaturation;
        StopSuffocation((uid, respirator));
        respirator.SuffocationCycles = 0;
        return true;
    }
}
