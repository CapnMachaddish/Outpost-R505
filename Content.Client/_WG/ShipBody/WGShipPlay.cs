using System.Numerics;
using Content.Shared._WG.ShipBody;

namespace Content.Client._WG.ShipBody;

/// <summary>One gesture as this client plays it.</summary>
public sealed class WGShipPlay
{
    public WGShipGestureEvent Message = default!;
    public WGShipGesturePrototype Gesture = default!;
    public EntityUid Ship;

    /// <summary>Seconds since it began.</summary>
    public float Age;

    /// <summary>The longest any part waits for its turn.</summary>
    public float LongestWait;

    /// <summary>Whether this player wants slow fades.</summary>
    public bool Slow;

    /// <summary>Whether it makes no sound and moves nothing but lamps for this player.</summary>
    public bool Silent;

    public float Depth = 1f;

    /// <summary>How many sounds of each track have played.</summary>
    public int[] Sounded = Array.Empty<int>();

    /// <summary>The knocks that stand in for lamps, and how many have sounded.</summary>
    public List<float>? HullBeats;
    public int HullSounded;

    /// <summary>For one that leads: the next lamp on the way, and since when it has been that one.</summary>
    public int Ahead;
    public float AheadSince;

    /// <summary>Whether it is played to the end. A slow fade takes longer than some gestures do.</summary>
    public bool Over => Age >= MathF.Max(Gesture.Length, Slow ? WGGestureScore.SlowFade : 0f) + LongestWait;
}

/// <summary>What is wanted of one lamp, door or thruster this frame.</summary>
public struct WGShipWant
{
    public float Level;
    public Color Color;
    public float Lean;
    public bool Slow;

    /// <summary>The number of the gesture that wants it.</summary>
    public int By;
}

/// <summary>A part of the ship this client can see, and where it is aboard.</summary>
public readonly record struct WGShipPart(EntityUid Uid, Vector2 Position);
