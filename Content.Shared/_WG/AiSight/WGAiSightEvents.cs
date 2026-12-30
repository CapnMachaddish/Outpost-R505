using Robust.Shared.Serialization;

namespace Content.Shared._WG.AiSight;

/// <summary>What a machine is, as far as an AI's plan tells them apart.</summary>
[Serializable, NetSerializable]
public enum WGAiMachineKind : byte
{
    Other,
    Door,
    Breaker,
    AirAlarm,
    Console,
    Battery,
    Generator,
    Shield,
    Gravity,
    Drive,
    Gun,
    Turret,
    Engine,
}

/// <summary>How a machine is doing. A machine that doesn't answer has none of these.</summary>
[Flags, Serializable, NetSerializable]
public enum WGAiMachineState : byte
{
    None = 0,

    /// <summary>It has power and a whole AI wire. Without it nothing else is told.</summary>
    Answers = 1 << 0,

    /// <summary>The AI can click it without a camera.</summary>
    Works = 1 << 1,

    /// <summary>A door is open, a console is in use, a breaker is on.</summary>
    Active = 1 << 2,

    Bolted = 1 << 3,
    Shocked = 1 << 4,
    Warning = 1 << 5,
    Danger = 1 << 6,

    /// <summary><see cref="WGAiMachine.Value"/> holds a charge in percent or a number of rounds.</summary>
    Counted = 1 << 7,
}

/// <summary>One machine on an AI's plan. The place is in sixteenths of a tile on the ship.</summary>
[Serializable, NetSerializable]
public readonly record struct WGAiMachine(NetEntity Machine, short X, short Y, WGAiMachineKind Kind, WGAiMachineState State, byte Value);

/// <summary>Eight by eight tiles: which of them machines watch, and which are in a quiet room. One bit a tile.</summary>
[Serializable, NetSerializable]
public readonly record struct WGAiSightChunk(short X, short Y, ulong Shape, ulong Quiet);

/// <summary>
/// Somebody seen only by a machine. The number is made up when they come into its sight and means nothing else, so the
/// client has no way to tell who it is. The place is in sixteenths of a tile on the ship.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct WGAiShape(ushort Id, short X, short Y, bool Small);

/// <summary>Sent to an AI's player: what changed in its ship's sight since the last one.</summary>
[Serializable, NetSerializable]
public sealed class WGAiSightEvent : EntityEventArgs
{
    /// <summary>The grid all places are on.</summary>
    public NetEntity Ship;

    /// <summary>Forget everything told before.</summary>
    public bool Start;

    public List<WGAiMachine> Machines = new();
    public List<NetEntity> GoneMachines = new();
    public List<WGAiSightChunk> Chunks = new();
    public List<WGAiShape> Shapes = new();
    public List<ushort> GoneShapes = new();

    public bool IsEmpty => !Start && Machines.Count == 0 && GoneMachines.Count == 0 && Chunks.Count == 0
        && Shapes.Count == 0 && GoneShapes.Count == 0;
}

/// <summary>Places and tiles as they are sent.</summary>
public static class WGAiSightUnits
{
    public const int ChunkSize = 8;
    private const float Steps = 16f;

    public static short Pack(float place) => (short) Math.Clamp(MathF.Round(place * Steps), short.MinValue, short.MaxValue);

    public static float Unpack(short place) => place / Steps;

    /// <summary>The bit of a tile in its chunk.</summary>
    public static ulong Bit(Vector2i relative) => 1UL << (relative.X * ChunkSize + relative.Y);
}
