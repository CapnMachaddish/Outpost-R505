using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>
/// A wall a heart root grew where one of the ship's own was lost. It never stands in the way of repairs, and goes as soon as
/// a real wall is back.
/// </summary>
[RegisterComponent]
public sealed partial class WGRootWallComponent : Component;

/// <summary>Raised on a heart root's wood when someone has burned it off with a welder.</summary>
[Serializable, NetSerializable]
public sealed partial class WGClearRootDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a heart root's wood when its Diona has pulled it up.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCutRootDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a Diona that has set a heart root in the deck.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPlantHeartDoAfterEvent : SimpleDoAfterEvent;
