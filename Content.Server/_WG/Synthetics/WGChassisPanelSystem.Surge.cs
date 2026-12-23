using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.Synthetics;

public sealed partial class WGChassisPanelSystem
{
    /// <summary>
    /// Takes one surge pump burst's charge and puts its heat in the torso. False, with the reason shown, when the
    /// chassis could not overclock now or the cell can't pay and stay above the overclock cut-off.
    /// </summary>
    public bool TryPaySurge(EntityUid body, float chargeShare, float heat)
    {
        if (!IsSynthetic(body) || !TryGetCell(body, out var cell))
        {
            _popup.PopupEntity(Loc.GetString("wg-servo-surge-refuse-chassis"), body, body);
            return false;
        }

        if (OverclockBlocker(body) != null || ChargeFraction(cell.Value.Comp) < OverclockMinCharge + chargeShare)
        {
            _popup.PopupEntity(Loc.GetString("wg-servo-surge-refuse"), body, body);
            return false;
        }

        _battery.ChangeCharge(cell.Value.Owner, -cell.Value.Comp.MaxCharge * chargeShare, cell.Value.Comp);
        foreach (var (torso, _) in _body.GetBodyChildrenOfType(body, BodyPartType.Torso))
        {
            _wounds.CreateOrMergeWound(torso, OverheatingWound, FixedPoint2.New(heat));
        }

        Overheat(body);
        PushState(body);
        return true;
    }
}
