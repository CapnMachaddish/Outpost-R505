using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>What a lent arm can do by itself.</summary>
[Serializable, NetSerializable]
public enum WGArmGesture : byte
{
    Wave,
    Point,
    ThumbsUp,
    Tap,
    Hold,
    LetGo,
}

/// <summary>A Diona moves the arm it lent.</summary>
public sealed partial class WGLentArmActionEvent : InstantActionEvent
{
    [DataField(required: true)]
    public WGArmGesture Gesture;
}

/// <summary>Raised on a Diona whose arm has had time to take hold of someone's stump.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLendArmDoAfterEvent : SimpleDoAfterEvent;
