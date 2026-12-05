using Content.Shared.Buckle.Components;

namespace Content.Shared._CE.ZLevels.Core.EntitySystems;

public abstract partial class CESharedZLevelsSystem
{
    /// <summary>
    /// Passes a seat's level change on to whoever is buckled to it: they ride along as its children, so their cached
    /// level would otherwise stay behind on the level they left.
    /// </summary>
    private void WgMoveRiders(EntityUid seat, ref CEZLevelMapMoveEvent ev)
    {
        if (!TryComp<StrapComponent>(seat, out var strap))
            return;

        foreach (var rider in strap.BuckledEntities)
        {
            RaiseLocalEvent(rider, ref ev);
        }
    }
}
