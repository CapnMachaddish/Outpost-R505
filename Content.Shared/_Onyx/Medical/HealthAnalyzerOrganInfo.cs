// WOLFGATE(Wolfmed): ported from Onyx for Wolfmed.
using Content.Shared._WG.Augments; // WOLFGATE(InnateOrgans)
using Content.Shared._WG.InnateOrgans; // WOLFGATE(InnateOrgans)
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes; // WOLFGATE(InnateOrgans)
using Robust.Shared.Serialization;

namespace Content.Shared._Onyx.Medical;

[Serializable, NetSerializable]
public readonly record struct HealthAnalyzerOrganInfo(
    NetEntity Entity,
    FixedPoint2 Health,
    FixedPoint2 MaxHealth,
    int Order,
    // WOLFGATE(InnateOrgans) START: the organ picked in the studio, and the part it is in where that isn't the usual one
    ProtoId<WGOrganOptionPrototype>? Innate = null,
    WGAugmentSlot? Place = null);
    // WOLFGATE END
