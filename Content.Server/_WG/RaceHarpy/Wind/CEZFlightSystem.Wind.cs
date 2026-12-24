using Content.Shared._CE.ZLevels.Flight.Components;

namespace Content.Server._CE.ZLevels.Flight;

public sealed partial class CEZFlightSystem
{
    /// <summary>Something else holds the flyer up until then, so its wings cost it no stamina.</summary>
    public void WgHoldUp(Entity<CEZFlyerComponent?> flyer, TimeSpan until)
    {
        if (Resolve(flyer, ref flyer.Comp, false) && flyer.Comp.NextStaminaDrain < until)
            flyer.Comp.NextStaminaDrain = until;
    }

    /// <summary>Nothing holds the flyer up any more: the next drain comes no later than one after any other.</summary>
    public void WgLetGo(Entity<CEZFlyerComponent?> flyer)
    {
        var next = _timing.CurTime + DrainInterval;
        if (Resolve(flyer, ref flyer.Comp, false) && flyer.Comp.NextStaminaDrain > next)
            flyer.Comp.NextStaminaDrain = next;
    }
}