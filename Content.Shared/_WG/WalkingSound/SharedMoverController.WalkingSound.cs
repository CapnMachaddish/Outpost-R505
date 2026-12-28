using Content.Shared._WG.WalkingSound;

namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    [Dependency] private WGWalkingSoundSystem _wgWalkingSounds = default!;

    /// <summary>Whether the outer clothing makes its own footsteps.</summary>
    private bool WearsLoudSuit(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && FootstepModifierQuery.HasComp(suit);
    }
}
