using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.Spoils;

/// <summary>Cutting a dead xeno's heart out whole.</summary>
[Serializable, NetSerializable]
public sealed partial class WGXenoDissectDoAfterEvent : SimpleDoAfterEvent;
