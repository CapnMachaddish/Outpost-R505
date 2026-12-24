namespace Content.Server._WG.Cooking;

public sealed partial class WGMealSystem
{
    /// <summary>
    /// A moment beside someone's own lamp: as much comfort as a hearth gives, up to the same cap. Whoever is warmed by a
    /// hearth already gets nothing more from the lamp.
    /// </summary>
    public void SitByLamp(EntityUid uid)
    {
        _nearHearths.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, HearthReach, _nearHearths);
        foreach (var hearth in _nearHearths)
        {
            if (_cooking.Warms(hearth))
                return;
        }

        AddComfort(uid, HearthComfort, HearthComfortCap);
    }
}
