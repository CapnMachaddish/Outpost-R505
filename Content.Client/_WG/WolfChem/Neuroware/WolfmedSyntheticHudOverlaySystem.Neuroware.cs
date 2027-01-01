using Content.Shared._WG.Synthetics;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.Wolfmed.Hud;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Wolfmed.Overlays;

public sealed partial class WolfmedSyntheticHudOverlaySystem
{
    [Dependency] private IPrototypeManager _wgPrototypes = default!;

    /// <summary>Intensity at which a program tears the screen like heavy damage does.</summary>
    private const float WGNeurowareGlitchAt = 0.6f;

    /// <summary>True when the owner has muted software faults from the chassis panel.</summary>
    private bool WGSoftwareMuted(EntityUid local)
    {
        return TryComp<WGChassisComponent>(local, out var chassis) && chassis.MuteSoftware;
    }

    /// <summary>
    /// How hard running neuroware drives the readout, 0-1: the strongest active tier, or half a crash. Muted, a program
    /// counts only while the server still lists its faults, which it does for an overdose.
    /// </summary>
    private float WGNeurowareIntensity(EntityUid local, WolfmedSyntheticHudComponent hud, bool muted)
    {
        if (!TryComp<WGIntoxicationComponent>(local, out var intox))
            return 0f;

        var intensity = 0f;
        foreach (var (profile, level) in intox.Levels)
        {
            if (!_wgPrototypes.TryIndex(profile, out var proto))
                continue;

            var tier = proto.TierAt(level);
            if (tier >= 0 && (!muted || WGFaultsListed(hud, proto)))
                intensity = MathF.Max(intensity, MathF.Max(proto.Tiers[tier].Overlay, 0.25f));
        }

        foreach (var profile in intox.Crashes.Keys)
        {
            if (_wgPrototypes.TryIndex(profile, out var proto) && proto.Crash != null)
                intensity = MathF.Max(intensity, proto.Crash.Overlay * 0.5f);
        }

        return Math.Clamp(intensity, 0f, 1f);
    }

    /// <summary>True when the readout lists any of a program's fault lines.</summary>
    private static bool WGFaultsListed(WolfmedSyntheticHudComponent hud, WGDrugProfilePrototype program)
    {
        foreach (var fault in hud.Faults)
        {
            if (program.Neuroware?.Faults.Contains(fault.Line) == true)
                return true;
        }

        return false;
    }
}
