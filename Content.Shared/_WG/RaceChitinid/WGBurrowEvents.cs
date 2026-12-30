using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceChitinid;

/// <summary>Raised on a Chitinid that wants to dig a burrow where it stands.</summary>
public sealed partial class WGDigBurrowActionEvent : InstantActionEvent;

/// <summary>Raised on a Chitinid that has dug long enough, or was stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGDigBurrowDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a burrow when someone has climbed into it, or was stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClimbInBurrowDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on someone in a burrow when they have climbed out, or were stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClimbOutBurrowDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a burrow when someone has shovelled it open, or was stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOpenBurrowDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Appearance of a burrow.</summary>
[Serializable, NetSerializable]
public enum WGBurrowVisuals : byte
{
    /// <summary>What it is dug in, a <see cref="WGBurrowGround"/>.</summary>
    Ground,
}

/// <summary>The kinds of ground a burrow takes its colour from.</summary>
[Serializable, NetSerializable]
public enum WGBurrowGround : byte
{
    Soil,
    Sand,
    Snow,
}
