using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Caverns;
using Content.Shared.Mobs.Components;

namespace Content.Shared._CE.ZLevels.Core.EntitySystems;

public abstract partial class CESharedZLevelsSystem
{
    [Dependency] private SharedWGCavernStairsSystem _wgStairs = default!;

    /// <summary>Keep walkers on the source map until the server completes the crossing.</summary>
    private bool WgWaitOnStairs(EntityUid uid, CEZPhysicsComponent body, bool sticky, int direction)
    {
        if (!sticky || !HasComp<MobStateComponent>(uid) || Transform(uid).MapUid is not { } map ||
            !TryMapOffset(map, direction, out var other) ||
            !HasComp<WGCavernLayerComponent>(direction > 0 ? map : other.Owner) ||
            !_wgStairs.WaitForCrossing(uid, map, other.Owner, direction))
            return false;

        body.LocalPosition = direction > 0 ? 0.999f : 0f;
        body.SleepTimer = 0f;
        return true;
    }

    /// <summary>Whether a body that just moved down a level came onto ground right under it, such as stairs, and so did not fall.</summary>
    // Read after the move, when the ground height is the new level's.
    private static bool WgSteppedDown(CEZPhysicsComponent body)
    {
        return body.LocalPosition - body.CachedGroundHeight <= AirborneHeightThreshold;
    }

    /// <summary>
    /// Whether a body in a cavern has solid ground over it that has no tiles to find: terrain that isn't loaded is
    /// empty, yet it is no hole. The server tells the two apart; a client can't, and answers for what it can predict.
    /// </summary>
    protected virtual bool WgSealedAbove(Entity<CEZPhysicsComponent> body)
    {
        return false;
    }
}
