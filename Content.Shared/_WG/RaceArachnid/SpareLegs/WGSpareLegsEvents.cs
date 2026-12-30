using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceArachnid.SpareLegs;

/// <summary>Raised on an Arachnid that lifts itself onto its back limbs, or sits back down.</summary>
public sealed partial class WGSpareLegsEvent : InstantActionEvent;

/// <summary>It is up.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSpareLegsDoAfterEvent : SimpleDoAfterEvent;
