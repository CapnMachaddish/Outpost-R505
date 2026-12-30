using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cyborgs;

/// <summary>Raised on a cyborg that finished fitting a module or power cell into itself.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBorgSelfInstallDoAfterEvent : SimpleDoAfterEvent;
