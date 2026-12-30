using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceRodentia.Nest;

/// <summary>Raised on a nest when someone has searched it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGNestSearchDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a nest when someone has pulled it apart.</summary>
[Serializable, NetSerializable]
public sealed partial class WGNestTearDoAfterEvent : SimpleDoAfterEvent;
