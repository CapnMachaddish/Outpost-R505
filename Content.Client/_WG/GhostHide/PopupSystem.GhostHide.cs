using Content.Client._WG.GhostHide;
using Robust.Shared.Map;

namespace Content.Client.Popups;

public sealed partial class PopupSystem
{
    /// <summary>Whether a popup is over somebody the player hid from their ghost.</summary>
    private bool WgOverHidden(EntityUid? entity, EntityCoordinates coordinates)
    {
        var hides = EntityManager.System<WGGhostHideSystem>();
        return entity is { } uid && hides.Covers(uid) || hides.Covers(coordinates.EntityId);
    }
}
