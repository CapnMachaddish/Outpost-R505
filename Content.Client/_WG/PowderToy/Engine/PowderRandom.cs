// Ported from The Powder Toy (GPL-3.0), src/common/tpt-rand.cpp. See LICENSE.txt.

using System.Runtime.CompilerServices;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>xoroshiro128+ by David Blackman and Sebastiano Vigna, drawing the same numbers as the original.</summary>
public sealed class PowderRandom
{
    private ulong _s0;
    private ulong _s1;

    public (ulong, ulong) State => (_s0, _s1);

    public PowderRandom(uint seed)
    {
        Seed(seed);
    }

    public void Seed(uint seed)
    {
        _s0 = seed;
        _s1 = seed;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Next()
    {
        var s0 = _s0;
        var s1 = _s1;
        var result = s0 + s1;

        s1 ^= s0;
        _s0 = ((s0 << 55) | (s0 >> 9)) ^ s1 ^ (s1 << 14);
        _s1 = (s1 << 36) | (s1 >> 28);

        return result;
    }

    /// <summary>A number of 31 bits.</summary>
    public uint Gen() => (uint) Next() & 0x7FFFFFFF;

    /// <summary>A number of 32 bits.</summary>
    public uint NextUint() => (uint) Next();

    /// <summary>A number from <paramref name="lower"/> to <paramref name="upper"/>, both included.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Between(int lower, int upper)
    {
        var r = (uint) Next();
        var span = (uint) upper - (uint) lower + 1u;
        return span == 0 ? lower : (int) (r % span) + lower;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Chance(int numerator, uint denominator)
    {
        // No odds at all would divide by zero. The original does; a save from another player can cause it.
        if (numerator < 0 || denominator == 0)
            return false;

        return Next() % denominator < (uint) numerator;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Uniform01()
    {
        return (uint) Next() / 4294967296f;
    }
}
