using Content.Shared._WG.FloorWeld;

namespace Content.Server.Rotatable;

public sealed partial class RotatableSystem
{
    /// <summary>Whether a floor weld keeps something from being rotated; tells whoever tried why.</summary>
    private bool WgFloorWelded(EntityUid uid, EntityUid player)
    {
        if (!HasComp<WGFloorWeldComponent>(uid))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-floor-weld-stuck"), uid, player);
        return true;
    }
}
