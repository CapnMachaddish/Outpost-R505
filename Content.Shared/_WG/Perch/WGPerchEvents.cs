using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Perch;

/// <summary>Clicking the perch alert hops down.</summary>
public sealed partial class WGPerchHopDownAlertEvent : BaseAlertEvent;

/// <summary>Someone finished shaking what another sits on.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPerchShakeDoAfterEvent : SimpleDoAfterEvent;

/// <summary>How a perch ended.</summary>
public enum WGPerchEnd : byte
{
    /// <summary>The sitter got down by itself, or was let down gently.</summary>
    HoppedDown,

    /// <summary>The sitter was knocked or shaken off.</summary>
    Tipped,

    /// <summary>The sitter is somewhere else already, such as in someone's arms.</summary>
    Gone,

    /// <summary>The perch is about to be saved, and a taken one isn't.</summary>
    Saved,
}

/// <summary>Raised on whoever sat on a perch, once they are off it.</summary>
[ByRefEvent]
public readonly record struct WGPerchEndedEvent(EntityUid Spot, WGPerchEnd End);
