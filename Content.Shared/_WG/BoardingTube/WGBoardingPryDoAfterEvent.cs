using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BoardingTube;

/// <summary>Prying a boarding tube off a hull from inside.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBoardingPryDoAfterEvent : SimpleDoAfterEvent;
