using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceReptilian;

/// <summary>A lizard lies in the warmth to soak it up.</summary>
public sealed partial class WGBaskActionEvent : InstantActionEvent;

/// <summary>Raised on a lizard once it is warmed through, or stops basking early.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBaskDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A lizard lets go of its tail to slip out of a grab.</summary>
public sealed partial class WGDropTailActionEvent : InstantActionEvent;

/// <summary>Appearance of a dropped tail.</summary>
[Serializable, NetSerializable]
public enum WGDroppedTailVisuals : byte
{
    /// <summary>Whether it still twitches.</summary>
    Twitching,
}

/// <summary>A lizard sheds its skin.</summary>
public sealed partial class WGShedSkinActionEvent : InstantActionEvent;

/// <summary>Raised on a lizard once its skin is off, or it moved before then.</summary>
[Serializable, NetSerializable]
public sealed partial class WGShedSkinDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a shed skin once someone has hung it on a wall.</summary>
[Serializable, NetSerializable]
public sealed partial class WGHangSkinDoAfterEvent : SimpleDoAfterEvent;
