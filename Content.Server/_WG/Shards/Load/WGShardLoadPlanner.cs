namespace Content.Server._WG.Shards.Load;

/// <summary>What is held back when a server has more to do than it can take. Each step keeps those before it.</summary>
public enum WGShardLoadStep : byte
{
    /// <summary>Nothing is.</summary>
    None,

    /// <summary>Nobody gets a new home.</summary>
    NoHomes,

    /// <summary>Gates nobody has been through yet stay dark.</summary>
    NoWild,

    /// <summary>A zone goes to disk soon after the last one has left it.</summary>
    StoreSoon,

    /// <summary>Fewer animals come near people, and no events begin.</summary>
    Quiet,
}

/// <summary>Raised when what is held back has changed.</summary>
[ByRefEvent]
public readonly record struct WGShardLoadChangedEvent(WGShardLoadStep Old, WGShardLoadStep New);

/// <summary>From what on a step counts. 0 turns either of the two off.</summary>
/// <param name="TickMs">Work in a tick, on average.</param>
/// <param name="FreeGb">Memory left on the computer.</param>
public readonly record struct WGShardLoadLimit(float TickMs, float FreeGb);

/// <summary>Works out what to hold back, from how busy the server is.</summary>
public static class WGShardLoadPlanner
{
    /// <summary>How much better than its limit it has to be before a step ends, so that none comes and goes.</summary>
    public const float Slack = 0.1f;

    /// <param name="limits">For the steps after <see cref="WGShardLoadStep.None"/>, in their order.</param>
    /// <param name="now">The step there is, which takes more to get out of than to get into.</param>
    /// <param name="freeGb">Null if it isn't known.</param>
    public static WGShardLoadStep Step(IReadOnlyList<WGShardLoadLimit> limits, WGShardLoadStep now, float tickMs, float? freeGb)
    {
        for (var i = limits.Count; i > 0; i--)
        {
            var (most, least) = limits[i - 1];
            if (i <= (int) now)
            {
                most *= 1 - Slack;
                least *= 1 + Slack;
            }

            if (most > 0 && tickMs >= most || least > 0 && freeGb is { } free && free <= least)
                return (WGShardLoadStep) i;
        }

        return WGShardLoadStep.None;
    }
}
