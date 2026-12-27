namespace Content.Server._WG.Cooking;

public sealed partial class WGMealSystem
{
    /// <summary>
    /// Comfort a nap gives every five seconds. With what fades in that time, a full minute of sleep and four more fill it
    /// to <see cref="HearthComfortCap"/>.
    /// </summary>
    private const float NapComfort = 1.75f;

    /// <summary>Whether someone is close enough to a lit hearth to be warmed by it.</summary>
    public bool IsByHearth(EntityUid uid)
    {
        _nearHearths.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, HearthReach, _nearHearths);
        foreach (var hearth in _nearHearths)
        {
            if (_cooking.Warms(hearth))
                return true;
        }

        return false;
    }

    /// <summary>Five seconds of a Felinid's nap, for the sleeper or whoever is slept on. It stops where a hearth's does.</summary>
    public void AddNapComfort(EntityUid uid)
    {
        AddComfort(uid, NapComfort, HearthComfortCap);
    }
}
