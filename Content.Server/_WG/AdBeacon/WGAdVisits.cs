namespace Content.Server._WG.AdBeacon;

/// <summary>Every ship one advertiser, a ship or a station's beacon, has reached.</summary>
internal sealed class WGAdvertiserState
{
    public readonly Dictionary<EntityUid, WGAdVisit> Visits = new();

    public float ShipRange;
}

/// <summary>One ship's current or last stay in range of an advertiser.</summary>
internal sealed class WGAdVisit
{
    public bool InRange { get; private set; } = true;

    /// <summary>Whether this stay hasn't had the advert yet.</summary>
    public bool IsDue => InRange && !_played;

    private bool _played;

    private TimeSpan? _lastPlayed;

    public void Leave()
    {
        InRange = false;
    }

    public void Return(TimeSpan now, TimeSpan cooldown)
    {
        InRange = true;
        _played = OnCooldown(now, cooldown);
    }

    public void Play(TimeSpan now)
    {
        _played = true;
        _lastPlayed = now;
    }

    public bool OnCooldown(TimeSpan now, TimeSpan cooldown)
    {
        return _lastPlayed is { } last && now - last < cooldown;
    }
}
