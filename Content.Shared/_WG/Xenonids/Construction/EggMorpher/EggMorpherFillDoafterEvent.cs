using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.Construction.EggMorpher;

[Serializable, NetSerializable]
public sealed partial class EggMorpherFillDoafterEvent : SimpleDoAfterEvent
{
    [DataField]
    public bool Transfered = false;
}
