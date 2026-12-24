using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceArachnid.WordWeb;

/// <summary>Raised on an Arachnid that picked a wall or a doorway to write across.</summary>
public sealed partial class WGWeaveWordsEvent : WorldTargetActionEvent;

/// <summary>The words are woven. What they say stays on the server until then.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWeaveWordsDoAfterEvent : SimpleDoAfterEvent;
