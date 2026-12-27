using Content.Shared.Humanoid;

namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    // A step's sound can come from the body itself: a naga's tail slithers.
    [Dependency] private SharedHumanoidAppearanceSystem _wgHumanoids = default!;
}
