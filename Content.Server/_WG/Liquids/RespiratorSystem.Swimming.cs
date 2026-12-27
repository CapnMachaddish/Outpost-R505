using Content.Server._WG.Liquids;
using Content.Server.Body.Components;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Liquids;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage.Components;

namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    [Dependency] private WGLiquidSystem _wgWater = default!;
    [Dependency] private WGSeaSpillSystem _wgSea = default!;
    [Dependency] private InternalsSystem _wgInternals = default!;

    private const float BreathEffortPerSecond = 5f;
    private static readonly Solution WaterSample = new("Water", 1);

    /// <summary>Pause the breath cycle without adding oxygen or drawing a test breath from a tank.</summary>
    private bool WgHoldBreath(EntityUid uid, RespiratorComponent respirator, BodyComponent body)
    {
        // A seated passenger can be exposed even when the movement cache has no contact.
        if (Transform(uid).GridUid is not { } grid ||
            !HasComp<WGSwimBelowComponent>(grid) && !HasComp<WGLiquidSurfaceComponent>(grid))
            return false;

        if (!_wgWater.HeadUnder(uid, _wgWater.Contact(uid)) ||
            !TryComp<StaminaComponent>(uid, out var stamina) || stamina.Critical ||
            !_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid) || HasComp<DebrainedComponent>(uid) ||
            _wolfmedBreathing.BreathingSuppressed(uid) || _wgInternals.AreInternalsWorking(uid))
            return false;

        if (WGSwimming.Reserve(stamina) <= 0f)
        {
            _wgSea.HoldRecovery(uid, stamina);
            return false;
        }

        if (respirator.Saturation <= respirator.SuffocationThreshold || respirator.SuffocationCycles > 0)
            return false;

        // Follow the installed lungs, including transplants and water breathers.
        var lungs = _bodySystem.GetBodyOrganEntityComps<LungComponent>((uid, body));
        if (lungs.Count == 0)
            return false;
        foreach (var lung in lungs)
        {
            if (GetSaturation(WaterSample, lung.Owner, out _) > 0)
                return false;
        }

        _wgSea.SpendEffort(uid, stamina, BreathEffortPerSecond * (float) respirator.UpdateInterval.TotalSeconds);
        return true;
    }
}
