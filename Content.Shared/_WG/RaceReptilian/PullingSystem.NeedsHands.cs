using Content.Shared.Movement.Pulling.Components;

namespace Content.Shared.Movement.Pulling.Systems;

public sealed partial class PullingSystem
{
    /// <summary>Sets whether a body needs a free hand to pull. One that now does lets go of what it holds without one.</summary>
    public void SetNeedsHands(Entity<PullerComponent?> ent, bool needsHands)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false) || ent.Comp.NeedsHands == needsHands)
            return;

        if (needsHands && ent.Comp.Pulling is { } load && TryComp<PullableComponent>(load, out var pulled))
            TryStopPull(load, pulled);

        ent.Comp.NeedsHands = needsHands;
        Dirty(ent.Owner, ent.Comp);
    }
}
