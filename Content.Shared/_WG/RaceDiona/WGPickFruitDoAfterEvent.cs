using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>Raised on a Diona when someone has picked a fruit off it, itself included.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPickFruitDoAfterEvent : SimpleDoAfterEvent;
