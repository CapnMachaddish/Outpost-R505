using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceVox;

/// <summary>Asks what the owner owes, and scratches it into a sheet of metal.</summary>
public sealed partial class WGScratchTokenActionEvent : InstantActionEvent;

/// <summary>Raised on the maker of a token when it is done.</summary>
[Serializable, NetSerializable]
public sealed partial class WGScratchTokenDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on the maker of a token that has been bitten through.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBiteTokenDoAfterEvent : SimpleDoAfterEvent;
