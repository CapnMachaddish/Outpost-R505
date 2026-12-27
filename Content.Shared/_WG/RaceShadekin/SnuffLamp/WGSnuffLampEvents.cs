using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceShadekin.SnuffLamp;

/// <summary>Lays a hand on a lamp to drink its light.</summary>
public sealed partial class WGSnuffLampActionEvent : EntityTargetActionEvent;

/// <summary>The hand was on the lamp long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSnuffLampDoAfterEvent : SimpleDoAfterEvent;
