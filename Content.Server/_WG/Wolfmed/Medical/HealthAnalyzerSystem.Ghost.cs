using Content.Server.Medical.Components;
using Content.Shared.MedicalScanner;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    /// <summary>Far enough for any map: a ghost's scan ends only when the patient leaves the map or is gone.</summary>
    private const float GhostScanRange = 100000f;

    /// <summary>
    /// Opens the analyzer's window for a ghost, on the ghost itself, with the same live report a held analyzer gives.
    /// Nothing is shown or told to the patient.
    /// </summary>
    public void GhostScan(EntityUid ghost, EntityUid patient)
    {
        // Unvalidated: the client checks what it receives as well, and a ghost can't interact, so every report was dropped.
        if (!_uiSystem.HasUi(ghost, HealthAnalyzerUiKey.Key))
            _uiSystem.SetUi(ghost, HealthAnalyzerUiKey.Key, new InterfaceData("HealthAnalyzerBoundUserInterface", requireInputValidation: false));

        var analyzer = EnsureComp<HealthAnalyzerComponent>(ghost);
        analyzer.MaxScanRange = GhostScanRange;
        analyzer.Silent = true;
        _uiSystem.OpenUi(ghost, HealthAnalyzerUiKey.Key, ghost);
        BeginAnalyzingEntity((ghost, analyzer), patient);
    }
}
