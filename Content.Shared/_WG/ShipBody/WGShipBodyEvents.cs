using Content.Shared._WG.Modsuits.RadialSelector;
using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.ShipBody;

/// <summary>Server to client: a ship makes a gesture. The one message for all of it; each client plays it on what it sees.</summary>
[Serializable, NetSerializable]
public sealed class WGShipGestureEvent : EntityEventArgs
{
    /// <summary>Names this one performance, to stop it.</summary>
    public int Id;

    public ProtoId<WGShipGesturePrototype> Gesture;
    public NetEntity Ship;

    /// <summary>How far each part goes, against what the score says.</summary>
    public float Depth = 1f;

    /// <summary>Where it is played, in the ship's own coordinates.</summary>
    public Vector2 Place;

    /// <summary>The side a hit came from, in the ship's own coordinates.</summary>
    public Vector2 Side;

    /// <summary>What plays the lamps' part: lamps, or their stand-in where none works.</summary>
    public WGGesturePart Lead;

    /// <summary>What it is about.</summary>
    public NetEntity? Target;

    /// <summary>Whom it leads, watches or talks to.</summary>
    public NetEntity? Person;

    /// <summary>Lamps taking part, in order. Null for a gesture of the whole ship.</summary>
    public List<NetEntity>? Lamps;

    public List<NetEntity>? Doors;
    public List<NetEntity>? Screens;

    /// <summary>The seconds of a rhythm that is played back.</summary>
    public List<float>? Beats;
}

/// <summary>Server to client: a gesture ends early.</summary>
[Serializable, NetSerializable]
public sealed class WGShipGestureStopEvent : EntityEventArgs
{
    public int Id;
}

/// <summary>Client to server: make this gesture.</summary>
[Serializable, NetSerializable]
public sealed class WGShipGestureRequest : EntityEventArgs
{
    public ProtoId<WGShipGesturePrototype> Gesture;

    /// <summary>What was under the mouse when the wheel opened.</summary>
    public NetEntity? Target;
}

/// <summary>Client to server: end the ship's mood, or switch its reflexes.</summary>
[Serializable, NetSerializable]
public sealed class WGShipBodySetRequest : EntityEventArgs
{
    /// <summary>Null to end the mood; else whether the ship moves by itself.</summary>
    public bool? Reflexes;
}

/// <summary>Server to the ship's mind alone: a hand on the ship.</summary>
[Serializable, NetSerializable]
public sealed class WGShipTouchEvent : EntityEventArgs
{
    public WGShipTouch Touch;
    public NetEntity Ship;

    /// <summary>Where, in the ship's own coordinates.</summary>
    public Vector2 Place;

    /// <summary>Seconds the mark stays.</summary>
    public float Length;

    /// <summary>Which hold this begins or ends, or 0. It says nothing of whose hand it is.</summary>
    public int Hold;

    /// <summary>What the hand feels like, never whose it is. Empty when it is gone.</summary>
    public string Words = string.Empty;
}

/// <summary>Ways to touch a ship.</summary>
[Serializable, NetSerializable]
public enum WGShipTouch : byte
{
    Pat,
    Knock,
    Hold,
    Lean,
    Slap,
    Shush,
    Speak,
    HighFive,

    /// <summary>The hand that was held there is gone.</summary>
    LetGo,
}

/// <summary>Someone keeps a hand on a wall, or leans on it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGShipHoldDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Opens the wheel of gestures on the owner's client.</summary>
public sealed partial class WGShipBodyActionEvent : InstantActionEvent, IWGWheelActionEvent;
