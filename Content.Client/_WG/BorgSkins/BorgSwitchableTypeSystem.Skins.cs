using Content.Shared.Silicons.Borgs.Components;

namespace Content.Client.Silicons.Borgs;

public sealed partial class BorgSwitchableTypeSystem
{
    /// <summary>
    /// Redraws a borg once its subtype is known. The type and subtype are separate components, so the type's state can
    /// arrive first, when there is no skin to draw yet.
    /// </summary>
    public void WgRefresh(EntityUid uid)
    {
        if (TryComp(uid, out BorgSwitchableTypeComponent? type))
            UpdateEntityAppearance((uid, type));
    }
}
