using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceVulpkanin;

/// <summary>Raised on a nose when it has sniffed something for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSniffDoAfterEvent : SimpleDoAfterEvent;
