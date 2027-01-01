using Content.Server.Medical.Components;
using Content.Shared.MedicalScanner;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    /// <summary>Far enough for any map: a ghost's scan ends only when the patient leaves the map or is gone.</summary>
    private const float GhostScanRange = 100000f;

    /// <summary>
    /// Opens the analyzer's window for a ghost or a visiting mentor, on that entity itself, with the same live report a
    /// held analyzer gives. Nothing is shown or told to the patient.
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

    /// <summary>Whether a scan from <see cref="GhostScan"/> is open on this patient.</summary>
    public bool IsGhostScanning(EntityUid ghost, EntityUid patient)
    {
        return TryComp<HealthAnalyzerComponent>(ghost, out var analyzer) && analyzer.ScannedEntity == patient
            && _uiSystem.IsUiOpen(ghost, HealthAnalyzerUiKey.Key, ghost);
    }

    /// <summary>Closes a scan from <see cref="GhostScan"/>, unless it has moved to another patient since.</summary>
    public void EndGhostScan(EntityUid ghost, EntityUid patient)
    {
        // No patient means the scan stopped by itself, as when the patient was deleted, and left the window open.
        if (!TryComp<HealthAnalyzerComponent>(ghost, out var analyzer)
            || analyzer.ScannedEntity is { } scanned && scanned != patient)
        {
            return;
        }

        _uiSystem.CloseUi(ghost, HealthAnalyzerUiKey.Key);
        if (analyzer.ScannedEntity == patient)
            StopAnalyzingEntity((ghost, analyzer), patient);
    }
}
