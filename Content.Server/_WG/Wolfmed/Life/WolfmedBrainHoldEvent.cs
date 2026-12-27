namespace Content.Server._WG.Wolfmed.Life;

/// <summary>
/// Asked of a body whose brain is running out of air: does anything besides CPR slow that? The slowest answer counts and
/// they never add up. A handler that stops answering leaves the clock where it is. A body that Wolfmed doesn't tick, such as
/// one in stasis that stops it, is never asked.
/// </summary>
[ByRefEvent]
public record struct WolfmedBrainHoldEvent
{
    public WolfmedBrainHoldEvent()
    {
    }

    /// <summary>The share of its usual speed the clock runs at.</summary>
    public float Factor { get; private set; } = 1f;

    /// <summary>Slows the clock to this share, unless something slows it more already.</summary>
    public void Slow(float factor)
    {
        Factor = Math.Clamp(factor, 0f, Factor);
    }
}
