using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.ShoulderLoad;

/// <summary>A crate is up on the shoulder.</summary>
[Serializable, NetSerializable]
public sealed partial class WGShoulderLiftDoAfterEvent : SimpleDoAfterEvent;
