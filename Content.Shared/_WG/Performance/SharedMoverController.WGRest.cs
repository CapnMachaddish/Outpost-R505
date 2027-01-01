using Content.Shared.Movement.Components;

namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    /// <summary>Whether the camera has finished turning, so another step of it would change nothing.</summary>
    protected static bool WgRotationSettled(InputMoverComponent mover)
    {
        // The second test is for a turn that ends a rounding error away from its target.
        return Angle.ShortestDistance(mover.RelativeRotation, mover.TargetRelativeRotation).Equals(Angle.Zero)
            || mover.RelativeRotation.Equals(mover.TargetRelativeRotation.FlipPositive());
    }
}
