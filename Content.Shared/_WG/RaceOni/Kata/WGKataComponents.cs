using Content.Shared._NF.Cloning;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.Kata;

/// <summary>One move of a kata.</summary>
[Serializable, NetSerializable]
public enum WGKataStep : byte
{
    Light,
    Heavy,
    Dodge,
    Parry,

    /// <summary>The heavy attack key, which a kata takes over for its last step.</summary>
    Grab,
}

/// <summary>Three moves that end in something else.</summary>
[Serializable, NetSerializable]
public enum WGKataKind : byte
{
    /// <summary>Two light blows, then into the open locker behind them.</summary>
    PutAway,

    /// <summary>Light blow, dodge, light blow, and the two have changed places.</summary>
    ChangePlaces,

    /// <summary>Parry, light blow, then up on the wall behind them by the collar.</summary>
    HangUp,

    /// <summary>Heavy blow, light blow, dodge, and everyone around sits down.</summary>
    Sweep,
}

/// <summary>The kata someone knows by heart, and how far into one they are.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGKataComponent : Component, ITransferredByCloning
{
    /// <summary>Those someone who picked none knows.</summary>
    [DataField]
    public List<WGKataKind> Usual = new() { WGKataKind.PutAway, WGKataKind.ChangePlaces, WGKataKind.Sweep };

    [DataField]
    public int Max = 3;

    /// <summary>Those picked at creation.</summary>
    [DataField]
    public List<WGKataKind> Picked = new();

    [ViewVariables, AutoNetworkedField]
    public List<WGKataKind> Known = new();

    /// <summary>How long the next step can take.</summary>
    [DataField]
    public TimeSpan StepTime = TimeSpan.FromSeconds(4);

    /// <summary>Stamina the last step costs.</summary>
    [DataField]
    public float Cost = 15f;

    /// <summary>How long the same person is safe from the same kata.</summary>
    [DataField]
    public TimeSpan Mercy = TimeSpan.FromSeconds(30);

    /// <summary>How near the locker or the wall has to be behind them, in tiles.</summary>
    [DataField]
    public float Behind = 1.6f;

    /// <summary>How far a sweep reaches, in tiles, and how long it sits people down.</summary>
    [DataField]
    public float SweepRange = 1.25f;

    [DataField]
    public TimeSpan SweepTime = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan HangTime = TimeSpan.FromSeconds(3);

    /// <summary>The steps so far, at most two. Replaced whole, never changed in place, so a wrong guess can be taken back.</summary>
    [ViewVariables, AutoNetworkedField]
    public List<WGKataStep> Steps = new();

    /// <summary>Whom they are doing it to.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Target;

    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan LastStep;
}

/// <summary>Someone who was at the end of a kata lately, and until when each can't be done to them again.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGKataCaughtComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public Dictionary<WGKataKind, TimeSpan> Until = new();
}

/// <summary>Someone hung on a wall by their collar. They can still shoot and guard, and the movement keys wriggle them loose.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGHungUpComponent : Component
{
    [ViewVariables, AutoPausedField]
    public TimeSpan Until;

    [ViewVariables]
    public EntityCoordinates Spot;
}

/// <summary>Raised on a body as the number of its kata steps changes, on the server and on clients.</summary>
[ByRefEvent]
public readonly record struct WGKataChangedEvent(int Steps);

/// <summary>
/// Raised on a body to ask whether it can end this kata now, on the server and on clients. Cancel it to leave the key or
/// the blow what it always is.
/// </summary>
[ByRefEvent]
public record struct WGKataAttemptEvent(WGKataKind Kind, EntityUid? Target, bool Cancelled = false);

/// <summary>Raised on a body that finished a kata. A sweep has no target.</summary>
[ByRefEvent]
public readonly record struct WGKataFinishedEvent(WGKataKind Kind, EntityUid? Target);

/// <summary>Sent by a client whose heavy attack key ends a kata.</summary>
[Serializable, NetSerializable]
public sealed class WGKataGrabEvent : EntityEventArgs;
