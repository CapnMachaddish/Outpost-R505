using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server._NF.Shipyard.Systems;

public sealed partial class ShipyardSystem
{
    /// <summary>
    /// Whether an item aboard a ship being sold is the ID card of a cyborg, or of a cyborg module, that is sold with it. One
    /// that holds a ship's deed is kept.
    /// </summary>
    private bool WGGoesWithCyborg(EntityUid item)
    {
        if (!HasComp<WGBorgIdCardComponent>(item) || HasComp<ShuttleDeedComponent>(item))
            return false;

        var holder = Transform(item).ParentUid;
        return HasComp<BorgChassisComponent>(holder) || HasComp<BorgModuleComponent>(holder);
    }
}
