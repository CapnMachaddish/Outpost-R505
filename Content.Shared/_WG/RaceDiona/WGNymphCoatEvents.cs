using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>A head nymph wants a coat that lies on the floor.</summary>
public sealed partial class WGWearCoatActionEvent : EntityTargetActionEvent;

/// <summary>A nymph wants out of the coat, or wants the stack to come down.</summary>
public sealed partial class WGLeaveCoatActionEvent : InstantActionEvent;

/// <summary>The nymph on top lets ghosts into the two below it.</summary>
public sealed partial class WGOpenLegsActionEvent : InstantActionEvent;

/// <summary>Raised on a head nymph that has buttoned the coat round all three.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWearCoatDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a coat full of nymphs that someone has opened.</summary>
[Serializable, NetSerializable]
public sealed partial class WGOpenCoatDoAfterEvent : SimpleDoAfterEvent;