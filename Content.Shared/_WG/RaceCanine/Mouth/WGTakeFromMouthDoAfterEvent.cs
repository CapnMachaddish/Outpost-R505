using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceCanine.Mouth;

/// <summary>Raised on a Canine when someone has worked a thing out of its mouth.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakeFromMouthDoAfterEvent : SimpleDoAfterEvent;
