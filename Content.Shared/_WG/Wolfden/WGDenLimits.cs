namespace Content.Shared._WG.Wolfden;

/// <summary>What staff may ask for at most, in the game and on the web panel.</summary>
public static class WGDenLimits
{
    /// <summary>A month.</summary>
    public const float LongestStir = 60 * 24 * 31;

    public const double LeastStir = 0.1;
    public const double MostStir = 10;

    /// <summary>Minutes an event is planned ahead, and minutes weather lasts.</summary>
    public const int LongestEvent = 24 * 60;

    /// <summary>Letters of anything staff type.</summary>
    public const int LongestText = 300;
}
