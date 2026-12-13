using Content.Shared._Onyx.Medical;
using Content.Shared._Shitmed.Targeting;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.LimbTargeting;

/// <summary>
/// The health analyzer's findings on one limb of a custom body: the zone it is aimed at through, its number there (0
/// where the zone holds no other) and the name its player gave it.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct WGLimbDiagnostic(
    TargetBodyPart Zone,
    byte Limb,
    string Name,
    HealthAnalyzerWoundDiagnostic Diagnostic);
