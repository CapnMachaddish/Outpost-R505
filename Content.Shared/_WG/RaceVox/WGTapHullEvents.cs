using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceVox;

/// <summary>Knocks on a wall or a shut door and listens.</summary>
public sealed partial class WGTapHullActionEvent : EntityTargetActionEvent;

/// <summary>Raised on a Vox that has listened to a hull long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTapHullDoAfterEvent : SimpleDoAfterEvent;
