using Robust.Shared.Serialization;

namespace Content.Shared._WG.ThrusterControl;

/// <summary>The way a group of engines moves the ship. The first four are the shuttle's thrust direction indices.</summary>
[Serializable, NetSerializable]
public enum WGEngineBank : byte
{
    Astern,
    Starboard,
    Forward,
    Port,
    Turn,
}

/// <summary>What an engine is doing, or why it isn't running.</summary>
[Serializable, NetSerializable]
public enum WGEngineState : byte
{
    Running,
    Off,
    NoPower,
    Overloaded,
    Blocked,
    Stopped,
}

/// <summary>One engine on a helm's Engines page.</summary>
/// <param name="Offset">Whole tiles from the console: X to starboard, Y forward.</param>
/// <param name="Power">Watts it asks for; zero while switched off.</param>
/// <param name="Thrust">Its rating where the ship is now, running or not.</param>
[Serializable, NetSerializable]
public readonly record struct WGEngineEntry(
    NetEntity Engine,
    string Name,
    Vector2i Offset,
    WGEngineBank Bank,
    WGEngineState State,
    float Power,
    float Thrust);

/// <summary>Sends an open helm the engines of the ship it flies.</summary>
[Serializable, NetSerializable]
public sealed class WGEngineListMessage(WGEngineEntry[] engines) : BoundUserInterfaceMessage
{
    public readonly WGEngineEntry[] Engines = engines;
}

/// <summary>Asks the helm to switch one engine, one bank, or every engine when neither is named.</summary>
[Serializable, NetSerializable]
public sealed class WGEngineSwitchMessage(bool enabled, WGEngineBank? bank = null, NetEntity? engine = null) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
    public readonly WGEngineBank? Bank = bank;
    public readonly NetEntity? Engine = engine;
}
