using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Weapons;

/// <summary>Raised on a loose ship gun once someone has levered it free.</summary>
[Serializable, NetSerializable]
public sealed partial class WGShipGunFreedDoAfterEvent : SimpleDoAfterEvent;
