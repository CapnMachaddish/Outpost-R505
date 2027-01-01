using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceChitinid;

/// <summary>Raised on a Chitinid that has held on to a radiation patient long enough, or was stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakeGlowDoAfterEvent : SimpleDoAfterEvent;
