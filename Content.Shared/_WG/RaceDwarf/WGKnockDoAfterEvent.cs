using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>Raised on a dwarf when it has listened to the rock for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGKnockDoAfterEvent : SimpleDoAfterEvent;
