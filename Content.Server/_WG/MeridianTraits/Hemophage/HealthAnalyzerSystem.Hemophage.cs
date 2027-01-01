using Content.Server._WG.MeridianTraits.Hemophage;

namespace Content.Server.Medical;

/// <summary>Gives a scan a hemophage's blood reserve, which also tells the analyzer it has a tumor for a heart.</summary>
public sealed partial class HealthAnalyzerSystem
{
    [Dependency] private WGHemophageSystem _wgHemophage = default!;

    /// <summary>The scanned body's blood reserve in units, or null when it is not a hemophage.</summary>
    private float? WGScanHemophageReserve(EntityUid target)
    {
        return _wgHemophage.GetReserve(target)?.Float();
    }
}
