namespace Content.Server._WG.Cooking;

public sealed partial class WGMealSystem
{
    /// <summary>
    /// A guest took a cup from their host's own hand: both gain the comfort of a shared pot, unless either had it from
    /// someone a moment ago.
    /// </summary>
    public void ShareGuestTea(EntityUid host, EntityUid guest)
    {
        var now = _timing.CurTime;
        if (TryComp<WGComfortComponent>(host, out var hosts) && SharedLately(hosts, now)
            || TryComp<WGComfortComponent>(guest, out var guests) && SharedLately(guests, now))
            return;

        foreach (var drinker in new[] { host, guest })
        {
            AddComfort(drinker, SharedMealComfort);
            if (TryComp<WGComfortComponent>(drinker, out var comfort))
                comfort.LastShared = now;
        }
    }
}