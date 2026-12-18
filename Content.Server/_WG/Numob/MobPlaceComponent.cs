using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Marks an entity as a place mobs know, of the kinds listed, whether or not it passes their whitelists.</summary>
[RegisterComponent]
public sealed partial class MobPlaceComponent : Component
{
    [DataField(required: true)]
    public List<ProtoId<MobPlaceKindPrototype>> Kinds = new();
}
