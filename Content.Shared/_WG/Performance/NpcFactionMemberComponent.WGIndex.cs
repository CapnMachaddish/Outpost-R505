namespace Content.Shared.NPC.Components;

/// <summary>What the faction index last read of a member, kept between filings.</summary>
public sealed partial class NpcFactionMemberComponent
{
    /// <summary>Whether the two fields below have been read since the member started or changed factions.</summary>
    internal bool WgRead;

    /// <summary>How far its body reaches from its centre, in metres.</summary>
    internal float WgReach;

    /// <summary>Its factions as bits.</summary>
    internal WgFactionMask WgMask;
}

/// <summary>A set of factions as bits, the last bit shared by every faction past the others.</summary>
internal struct WgFactionMask
{
    public const int Overflow = 127;

    private ulong _low;
    private ulong _high;

    public void Set(int bit)
    {
        if (bit < 64)
            _low |= 1UL << bit;
        else
            _high |= 1UL << (bit - 64);
    }

    public void Add(WgFactionMask other)
    {
        _low |= other._low;
        _high |= other._high;
    }

    public readonly bool Shares(WgFactionMask other)
    {
        return (_low & other._low) != 0 || (_high & other._high) != 0;
    }

    public readonly bool SharesBelowOverflow(WgFactionMask other)
    {
        return (_low & other._low) != 0 || (_high & other._high & ~(1UL << (Overflow - 64))) != 0;
    }
}
