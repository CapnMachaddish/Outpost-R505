using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSkrell.LastThoughts;

/// <summary>Kneels by someone who died and listens for what is left.</summary>
public sealed partial class WGSkrellLastThoughtsActionEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGSkrellLastThoughtsDoAfterEvent : SimpleDoAfterEvent;
