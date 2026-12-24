using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>Raised on a maker when it has struck its mark on something.</summary>
[Serializable, NetSerializable]
public sealed partial class WGStrikeMarkDoAfterEvent : SimpleDoAfterEvent;
