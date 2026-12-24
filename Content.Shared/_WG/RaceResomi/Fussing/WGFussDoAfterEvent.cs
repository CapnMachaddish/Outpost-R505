using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceResomi.Fussing;

/// <summary>Raised on a Resomi that has fussed over someone for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFussDoAfterEvent : SimpleDoAfterEvent;
