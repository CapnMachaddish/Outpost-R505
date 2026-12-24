using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceRodentia.Cheeks;

/// <summary>Raised on a Rodentia that opens or closes its cheeks.</summary>
public sealed partial class WGCheeksActionEvent : InstantActionEvent;

/// <summary>Sent from the strip window by someone who wants to go through its owner's cheeks.</summary>
[Serializable, NetSerializable]
public sealed class WGCheeksSearchMessage : BoundUserInterfaceMessage;

/// <summary>Raised on a Rodentia when someone has gone through its cheeks.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCheeksSearchDoAfterEvent : SimpleDoAfterEvent;
