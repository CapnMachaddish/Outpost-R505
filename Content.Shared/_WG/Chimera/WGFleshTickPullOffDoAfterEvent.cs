using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Chimera;

/// <summary>Raised on a latched flesh tick when somebody finishes pulling it off its host.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFleshTickPullOffDoAfterEvent : SimpleDoAfterEvent;
