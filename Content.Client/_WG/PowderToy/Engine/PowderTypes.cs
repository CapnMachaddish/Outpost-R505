// Ported from The Powder Toy (GPL-3.0), src/common/Vec2.h, src/graphics/Pixel.h and src/simulation/Stickman.h. See
// LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>A point or offset in particles.</summary>
public struct Vec2f
{
    public float X;
    public float Y;

    public Vec2f(float x, float y)
    {
        X = x;
        Y = y;
    }

    public static Vec2f operator +(Vec2f a, Vec2f b) => new(a.X + b.X, a.Y + b.Y);

    public static Vec2f operator -(Vec2f a, Vec2f b) => new(a.X - b.X, a.Y - b.Y);

    public static Vec2f operator -(Vec2f a) => new(-a.X, -a.Y);

    public static Vec2f operator *(Vec2f a, float b) => new(a.X * b, a.Y * b);
}

/// <summary>A pixel or an offset in pixels.</summary>
public struct Vec2i
{
    public int X;
    public int Y;

    public Vec2i(int x, int y)
    {
        X = x;
        Y = y;
    }

    public static Vec2i operator +(Vec2i a, Vec2i b) => new(a.X + b.X, a.Y + b.Y);

    public static Vec2i operator -(Vec2i a, Vec2i b) => new(a.X - b.X, a.Y - b.Y);

    public static Vec2i operator *(Vec2i a, int b) => new(a.X * b, a.Y * b);
}

/// <summary>A colour without transparency.</summary>
public readonly struct Rgb
{
    public readonly byte Red;
    public readonly byte Green;
    public readonly byte Blue;

    public Rgb(byte red, byte green, byte blue)
    {
        Red = red;
        Green = green;
        Blue = blue;
    }

    public static Rgb Unpack(uint colour) => new((byte) (colour >> 16), (byte) (colour >> 8), (byte) colour);

    public uint Pack() => (uint) (Red << 16 | Green << 8 | Blue);

    public static implicit operator Rgb(uint colour) => Unpack(colour);
}

/// <summary>How far a piston can push a stack.</summary>
public readonly record struct StackData(int Pushed, int Spaces);

/// <summary>A stickman or fighter: the player's controls, its legs and its powers.</summary>
public sealed class Stickman
{
    /// <summary>Held controls: 1 left, 2 right, 4 up, 8 down.</summary>
    public int Comm;
    public int Pcomm;
    public int Pdir;
    public int Elem;
    public Vec2f DownVec = new(0, 1);
    public readonly Vec2f[] Legs = new Vec2f[4];
    public readonly Vec2f[] Legsp = new Vec2f[4];
    public readonly Vec2f[] Accs = new Vec2f[4];
    public bool Spwn;
    public uint Frames;
    public bool RocketBoots;
    public bool Fan;
    public int GaitState;
    public int GaitTimer;
    public bool JumpAllowed;
    public bool IsJumping;
    public bool DashAllowed;
    public int SwimCounter;
    public bool IsSwimming;
    public bool Legacy;

    // Fighters only.
    public int Frustration;
    public int PrevLife;
    public float PrevScore;

    /// <summary>Copies what is needed to draw it.</summary>
    public void CopyFrom(Stickman from)
    {
        Comm = from.Comm;
        Elem = from.Elem;
        DownVec = from.DownVec;
        Frames = from.Frames;
        RocketBoots = from.RocketBoots;
        Fan = from.Fan;
        IsSwimming = from.IsSwimming;
        Array.Copy(from.Legs, Legs, Legs.Length);
    }
}

/// <summary>Pixels waiting to be looked at in a flood fill.</summary>
public sealed class CoordStack
{
    private int[] _items = new int[1024];

    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Push(int x, int y)
    {
        if (Count == _items.Length)
            Array.Resize(ref _items, Count * 2);

        _items[Count++] = y * XRes + x;
    }

    public void Pop(out int x, out int y)
    {
        var item = _items[--Count];
        x = item % XRes;
        y = item / XRes;
    }
}
