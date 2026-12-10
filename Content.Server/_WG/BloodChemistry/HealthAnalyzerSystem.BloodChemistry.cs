using Content.Server._WG.BloodChemistry;
using Content.Shared._WG.BloodChemistry;
using Robust.Shared.Prototypes;

namespace Content.Server.Medical;

/// <summary>Gives a scan the body's blood chemistry.</summary>
public sealed partial class HealthAnalyzerSystem
{
    [Dependency] private WGBloodChemistrySystem _wgBloodChemistry = default!;

    /// <summary>The scanned body's blood chemistry, or null when its blood has none.</summary>
    private ProtoId<WGBloodChemistryPrototype>? WGScanBloodChemistry(EntityUid target)
    {
        if (_wgBloodChemistry.GetChemistry(target) is not { } chemistry)
            return null;

        return new ProtoId<WGBloodChemistryPrototype>(chemistry.ID);
    }
}
