using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cyborgs;

/// <summary>An AI opens its menu of the consoles and alarms on its ship.</summary>
public sealed partial class WGAiSystemsActionEvent : InstantActionEvent;

/// <summary>An AI moves its view to the latest alarm that has a place.</summary>
public sealed partial class WGAiViewAlarmActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public enum WGAiSystemsUiKey : byte
{
    Key,
}

/// <summary>What a ship alarm is about.</summary>
[Serializable, NetSerializable]
public enum WGAiAlarmKind : byte
{
    Breach,
    Fire,
    Power,
    Boarding,
}

/// <summary>A console the AI could click now.</summary>
[Serializable, NetSerializable]
public readonly record struct WGAiConsoleEntry(NetEntity Console, string Name);

/// <summary>An alarm in the menu. <see cref="Placed"/> is false when no camera shows where it is.</summary>
[Serializable, NetSerializable]
public readonly record struct WGAiAlarmEntry(int Id, WGAiAlarmKind Kind, int Count, bool Placed, TimeSpan At);

[Serializable, NetSerializable]
public sealed class WGAiSystemsState : BoundUserInterfaceState
{
    public List<WGAiConsoleEntry> Consoles = new();

    /// <summary>The latest alarms, newest first.</summary>
    public List<WGAiAlarmEntry> Alarms = new();

    public bool Muted;

    /// <summary>The name of the ship, without its number, if the AI owns it and can rename it.</summary>
    public string? ShipName;
}

/// <summary>Renames the ship the AI owns.</summary>
[Serializable, NetSerializable]
public sealed class WGAiRenameShipMessage(string name) : BoundUserInterfaceMessage
{
    public string Name = name;
}

/// <summary>Opens a console from the menu.</summary>
[Serializable, NetSerializable]
public sealed class WGAiOpenConsoleMessage(NetEntity console) : BoundUserInterfaceMessage
{
    public NetEntity Console = console;
}

/// <summary>Moves the AI's view to an alarm.</summary>
[Serializable, NetSerializable]
public sealed class WGAiViewAlarmMessage(int id) : BoundUserInterfaceMessage
{
    public int Id = id;
}

/// <summary>Mutes or unmutes the alarms' chat lines and sound. The menu keeps listing them.</summary>
[Serializable, NetSerializable]
public sealed class WGAiMuteAlarmsMessage(bool muted) : BoundUserInterfaceMessage
{
    public bool Muted = muted;
}

/// <summary>Looks again at what the AI can click.</summary>
[Serializable, NetSerializable]
public sealed class WGAiRefreshSystemsMessage : BoundUserInterfaceMessage;
