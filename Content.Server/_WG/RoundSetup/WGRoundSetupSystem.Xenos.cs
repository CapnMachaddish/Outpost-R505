using Content.Shared._WG.Xenonids;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._WG.RoundSetup;

public sealed partial class WGRoundSetupSystem
{
    /// <summary>The error and popup shown to a xeno who tries to found a crew.</summary>
    private const string XenoCrewRefused = "wg-round-setup-error-xeno";

    [Dependency] private SharedPopupSystem _setupPopup = default!;

    /// <summary>Whether the player is playing a xeno, who belongs to the hive and can't found a crew. Says why if so.</summary>
    private bool RefuseXenoCrew(ICommonSession session)
    {
        if (session.AttachedEntity is not { } body || !HasComp<XenoComponent>(body))
            return false;

        _setupPopup.PopupEntity(Loc.GetString(XenoCrewRefused), body, body, PopupType.MediumCaution);
        return true;
    }
}
