using Content.Shared._WG.FloorWeld;
using Content.Shared.Construction;
using Content.Shared.Interaction;

namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    /// <summary>Whether a construction step someone tries is refused by a floor weld; tells them why.</summary>
    private bool WgFloorWelded(EntityUid uid, object args)
    {
        if (!HasComp<WGFloorWeldComponent>(uid))
            return false;

        var user = args switch
        {
            InteractUsingEvent interact => interact.User,
            ConstructionInteractDoAfterEvent doAfter => doAfter.User,
            _ => EntityUid.Invalid,
        };
        if (user.IsValid())
            _popup.PopupEntity(Loc.GetString("wg-floor-weld-stuck"), uid, user);

        return true;
    }
}
