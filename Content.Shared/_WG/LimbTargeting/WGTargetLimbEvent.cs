using Robust.Shared.Serialization;

namespace Content.Shared._WG.LimbTargeting;

/// <summary>Sent by a player choosing which limb of the zone they target they mean.</summary>
[Serializable, NetSerializable]
public sealed class WGTargetLimbEvent(byte limb) : EntityEventArgs
{
    public readonly byte Limb = limb;
}
