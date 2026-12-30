using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.AiSight;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    [Dependency] private SharedWGAiSightSystem _wgSight = default!;

    /// <summary>Whether an AI sleeps, as its core has no power.</summary>
    private bool WGSleeps(EntityUid ai) => HasComp<WGAiAsleepComponent>(ai);

    /// <summary>
    /// Whether an AI reaches a machine without a camera, because the machine reports to it. Not for a body plugged into a
    /// helm, an AI that looks out of a loose core, nor for a machine that asks for a camera. The caller has checked that both are on one grid.
    /// </summary>
    public bool WGReportsIn(EntityUid ai, EntityUid target)
    {
        return HasComp<StationAiHeldComponent>(ai)
            && !WGLooksFromCore(ai)
            && TryComp(target, out StationAiWhitelistComponent? machine)
            && machine is { Enabled: true, WGNeedsCamera: false }
            && _wgSight.Reports(target);
    }
}
