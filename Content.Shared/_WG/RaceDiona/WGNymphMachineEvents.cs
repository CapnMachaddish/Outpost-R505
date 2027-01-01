using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>Raised on a nymph that has climbed far enough into a machine to vanish in it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClimbMachineDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a machine that someone has shaken for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGShakeMachineDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A nymph rattles the machine it sits in.</summary>
public sealed partial class WGRattleMachineActionEvent : InstantActionEvent;

/// <summary>A nymph climbs out of the machine it sits in.</summary>
public sealed partial class WGLeaveMachineActionEvent : InstantActionEvent;