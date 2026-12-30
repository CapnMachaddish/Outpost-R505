using Content.Server._WG.Intimacy;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    [Dependency] private ReproductionSystem _wgPregnancy = default!;
}
