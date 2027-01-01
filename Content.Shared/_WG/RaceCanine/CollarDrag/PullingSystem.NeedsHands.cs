using Content.Shared.Movement.Pulling.Components;

namespace Content.Shared.Movement.Pulling.Systems;

public sealed partial class PullingSystem
{
    /// <summary>Sets whether a puller needs a hand to pull. Call it while nothing is being pulled.</summary>
    public void WgSetNeedsHands(Entity<PullerComponent> puller, bool needsHands)
    {
        puller.Comp.NeedsHands = needsHands;
    }
}
