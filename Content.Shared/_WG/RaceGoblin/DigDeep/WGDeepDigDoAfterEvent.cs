using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceGoblin.DigDeep;

/// <summary>Raised on the digger when they reach the bottom of a bin, or give up.</summary>
[Serializable, NetSerializable]
public sealed partial class WGDeepDigDoAfterEvent : SimpleDoAfterEvent;
