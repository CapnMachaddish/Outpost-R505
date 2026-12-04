using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Shared._Onyx.Medical;
using Content.Shared._Shitmed.Targeting;

namespace Content.Client._WG.LimbTargeting;

/// <summary>What a card of the health analyzer is about: a zone, or one of the limbs of a custom body in it.</summary>
public readonly record struct WGLimbCard(TargetBodyPart Zone, byte Limb = 0)
{
    /// <summary>Every card a scan has, head to foot, with the tails after the legs.</summary>
    public static IEnumerable<(WGLimbCard Card, HealthAnalyzerWoundDiagnostic Diagnostic)> All(HealthAnalyzerWoundDiagnostics scan)
    {
        foreach (var zone in SharedTargetingSystem.GetValidParts())
        {
            foreach (var card in InZone(scan, zone))
            {
                yield return card;
            }
        }

        foreach (var card in InZone(scan, TargetBodyPart.Groin))
        {
            yield return card;
        }
    }

    private static IEnumerable<(WGLimbCard, HealthAnalyzerWoundDiagnostic)> InZone(HealthAnalyzerWoundDiagnostics scan, TargetBodyPart zone)
    {
        var found = false;
        if (scan.Limbs != null)
        {
            foreach (var limb in scan.Limbs)
            {
                if (limb.Zone != zone)
                    continue;

                found = true;
                yield return (new WGLimbCard(zone, limb.Limb), limb.Diagnostic);
            }
        }

        if (!found && scan.Parts.TryGetValue(zone, out var diagnostic))
            yield return (new WGLimbCard(zone), diagnostic);
    }

    /// <summary>The findings this card is about, while there are any.</summary>
    public HealthAnalyzerWoundDiagnostic? Find(HealthAnalyzerWoundDiagnostics? scan)
    {
        if (scan == null)
            return null;

        foreach (var (card, diagnostic) in All(scan))
        {
            if (card == this)
                return diagnostic;
        }

        return null;
    }

    /// <summary>Whether aiming at a zone, and one of its limbs or any, is aiming at this.</summary>
    public bool IsTargeted(TargetBodyPart? zone, byte limb)
    {
        return zone == Zone && (Limb == 0 || limb == 0 || limb == Limb);
    }

    /// <summary>What the limb is called: what its custom body calls it, or the zone.</summary>
    public string Name(HealthAnalyzerWoundDiagnostics? scan)
    {
        if (scan?.Limbs != null && Zone is not (TargetBodyPart.Head or TargetBodyPart.Torso))
        {
            foreach (var limb in scan.Limbs)
            {
                if (limb.Zone == Zone && limb.Limb == Limb)
                    return limb.Name;
            }
        }

        return TargetingControl.WgPartName(Zone);
    }
}
