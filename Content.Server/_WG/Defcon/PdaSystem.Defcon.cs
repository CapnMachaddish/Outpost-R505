using Content.Server._WG.Defcon;
using Content.Shared.PDA;

namespace Content.Server.PDA;

/// <summary>Shows the sector DEFCON on the PDA's alert line.</summary>
public sealed partial class PdaSystem
{
    [Dependency] private WGDefconSystem _defcon = default!;

    private void InitializeDefcon()
    {
        SubscribeLocalEvent<WGDefconChangedEvent>(_ => UpdateOpenPdasForDefcon());
    }

    /// <summary>Refreshes open PDAs for their viewers, so the viewer's balance is kept.</summary>
    private void UpdateOpenPdasForDefcon()
    {
        var query = AllEntityQuery<PdaComponent>();
        while (query.MoveNext(out var uid, out var pda))
        {
            if (!_ui.IsUiOpen(uid, PdaUiKey.Key))
                continue;

            foreach (var actor in _ui.GetActors(uid, PdaUiKey.Key))
            {
                UpdatePdaUi(uid, pda, actor);
            }
        }
    }

    /// <summary>
    /// Puts the sector DEFCON in the PDA's alert line in place of the legacy alert level, while DEFCON is on. Once it is
    /// off, a DEFCON level left on the PDA is cleared, so the line falls back to the legacy level or to unknown.
    /// </summary>
    private bool WgDefconAlertLevel(PdaComponent pda)
    {
        if (_defcon.PdaAlert() is not { } alert)
        {
            if (pda.StationAlertLevel?.StartsWith(WGDefconSystem.PdaAlertPrefix, StringComparison.Ordinal) == true)
            {
                pda.StationAlertLevel = null;
                pda.StationAlertColor = Color.White;
            }

            return false;
        }

        pda.StationAlertLevel = alert.Level;
        pda.StationAlertColor = alert.Color;
        return true;
    }
}
