using Content.Server.Body.Components;
using Content.Shared.FixedPoint;

namespace Content.Server.Body.Systems;

// A larger body holds more blood (CharacterSize).
public sealed partial class BloodstreamSystem
{
    /// <summary>Sets the blood limit and scales the blood in the stream so the body keeps the share it had.</summary>
    public void WgResizeBlood(Entity<BloodstreamComponent> ent, FixedPoint2 max)
    {
        ent.Comp.BloodMaxVolume = max;
        if (!_solutionContainerSystem.ResolveSolution(ent.Owner, ent.Comp.BloodSolutionName, ref ent.Comp.BloodSolution, out var stream)
            || stream.MaxVolume <= FixedPoint2.Zero)
            return;

        var change = FixedPoint2.New(stream.Volume.Float() * max.Float() / stream.MaxVolume.Float()) - stream.Volume;
        if (change > FixedPoint2.Zero)
        {
            _solutionContainerSystem.SetCapacity(ent.Comp.BloodSolution.Value, max);
            TryModifyBloodLevel(ent, change, ent.Comp);
            return;
        }

        // Shrinking takes the excess away without spilling it.
        if (change < FixedPoint2.Zero)
            _solutionContainerSystem.SplitSolution(ent.Comp.BloodSolution.Value, -change);
        _solutionContainerSystem.SetCapacity(ent.Comp.BloodSolution.Value, max);
    }
}
