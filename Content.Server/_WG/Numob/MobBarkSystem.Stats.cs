namespace Content.Server._WG.Numob;

public sealed partial class MobBarkSystem
{
    private static readonly int KindCount = Enum.GetValues<MobBarkKind>().Length;

    private readonly long[] _fired = new long[KindCount];
    private readonly long[] _dropped = new long[KindCount * (int) MobBarkDrop.Count];

    /// <summary>How often a bark kind was said since the last reset. Replies are not counted.</summary>
    public long Fired(MobBarkKind kind)
    {
        return _fired[(int) kind];
    }

    /// <summary>How often a bark kind was not said for a reason since the last reset.</summary>
    public long Dropped(MobBarkKind kind, MobBarkDrop reason)
    {
        return _dropped[(int) kind * (int) MobBarkDrop.Count + (int) reason];
    }

    /// <summary>Zeroes the counters that <c>numob barks</c> prints.</summary>
    public void ResetStats()
    {
        Array.Clear(_fired);
        Array.Clear(_dropped);
    }

    /// <summary>Counts a bark that was not said. Always false, for the caller to return.</summary>
    private bool Drop(MobBarkKind kind, MobBarkDrop reason)
    {
        _dropped[(int) kind * (int) MobBarkDrop.Count + (int) reason]++;
        return false;
    }
}
