namespace Content.Server._WG.Cooking;

public sealed partial class WGMealSystem
{
    /// <summary>Five seconds curled up in a nest: as much comfort as a lit hearth gives, and it stops at the same point.</summary>
    public void AddNestComfort(EntityUid uid)
    {
        AddComfort(uid, HearthComfort, HearthComfortCap);
    }
}
