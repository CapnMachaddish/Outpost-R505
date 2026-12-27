using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceFelionoid.Pride;

/// <summary>Someone has finished clawing a body open.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClawOpenDoAfterEvent : SimpleDoAfterEvent;
