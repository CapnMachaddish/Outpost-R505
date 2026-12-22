using Content.Shared.Input;
using Robust.Client.Placement;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.Client._WG.Input;

/// <summary>
/// Lets a key do every action bound to it. Some actions claim the press even when they did nothing, and whichever was
/// bound last runs first, so changing one bind used to stop the others on the same key.
/// </summary>
public static class WGSharedKeys
{
    /// <summary>Whether the other actions bound to the pressed key still get it after this one ran.</summary>
    public static bool PassesOn(BoundKeyFunction function, IEntitySystemManager systems)
    {
        if (function == ContentKeyFunctions.ToggleStanding)
            return true;

        return function == EngineKeyFunctions.EditorRotateObject
               && !systems.GetEntitySystem<PlacementSystem>().IsActive;
    }
}