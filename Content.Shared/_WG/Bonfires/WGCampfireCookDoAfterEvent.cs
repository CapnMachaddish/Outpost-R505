using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Bonfires;

/// <summary>Holding meat over a fire until it is cooked.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCampfireCookDoAfterEvent : SimpleDoAfterEvent;
