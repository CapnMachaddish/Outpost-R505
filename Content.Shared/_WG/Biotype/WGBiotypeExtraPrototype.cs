using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._WG.Biotype;

/// <summary>
/// What bodies of one biotype have besides its <see cref="WGBiotypePrototype"/>, for some species or for all. A body gets what it
/// lacks when its biotype is applied, and loses that again with the next change of its biotype or species.
/// </summary>
[Prototype("wgBiotypeExtra")]
public sealed partial class WGBiotypeExtraPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<WGBiotypeExtraPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    [DataField]
    public WGBiotype Biotype;

    /// <summary>The species it is for. Empty for every one.</summary>
    [DataField]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    /// <summary>Whether it shows on a body, so that the dolls of the character creator have it too.</summary>
    [DataField]
    public bool Doll;

    /// <summary>The components. One that the body has already stays as it is.</summary>
    [DataField, AlwaysPushInheritance]
    public ComponentRegistry Components = new();
}
