using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.Tripod;

/// <summary>Plant your feet, or get up again.</summary>
public sealed partial class WGTripodActionEvent : InstantActionEvent;

/// <summary>Raised on a body as its feet are planted, and as it gets up or is knocked out of it.</summary>
[ByRefEvent]
public readonly record struct WGPlantedChangedEvent(bool Planted);

/// <summary>Raised on a body as its gun comes off a planted shoulder.</summary>
[ByRefEvent]
public readonly record struct WGGunLiftedEvent;

/// <summary>Feet are planted.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPlantDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Up and about again.</summary>
[Serializable, NetSerializable]
public sealed partial class WGUnplantDoAfterEvent : SimpleDoAfterEvent;
