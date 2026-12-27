using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Scents;

/// <summary>Raised on a bottle of perfume when somebody has been sprayed with it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPerfumeDoAfterEvent : SimpleDoAfterEvent;
