using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Server._WG.Numob;

/// <summary>A set of components merged onto a mob when it gets the mob AI. A trait may build on parent traits.</summary>
[Prototype]
public sealed partial class MobTraitPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MobTraitPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    [DataField(required: true)]
    public MobTraitLayer Layer;

    /// <summary>Traits this one brings along. Each merges just before it, so this trait's own values win.</summary>
    [DataField]
    public List<ProtoId<MobTraitPrototype>> Includes = new();

    // NumobSystem reads these from the raw prototype YAML, so it can merge fields across traits.
    /// <summary>The components the trait adds or changes, merged over its parents' as an entity's are.</summary>
    [DataField, AlwaysPushInheritance]
    public ComponentRegistry Components = new();

    /// <summary>
    /// Subtrees the trait adds to slot compounds of the shared layers (<c>WGNumobSlot*</c> in numob.yml), by slot, so
    /// a family on the default root gets the behaviour without a root of its own (<see cref="MobTraitSlotSystem"/>).
    /// </summary>
    [DataField]
    public Dictionary<string, List<string>> Slots = new();
}

/// <summary>Where a trait sits in the merge order. Later layers override earlier ones.</summary>
public enum MobTraitLayer : byte
{
    /// <summary>What kind of creature the mob is. One per mob, the last listed wins.</summary>
    Body,

    /// <summary>How the mob fights. One per mob, the last listed wins.</summary>
    Doctrine,

    /// <summary>An extra behaviour. A mob can have several.</summary>
    Ability,

    /// <summary>Changes only components the mob has from its prototype or earlier traits. Several allowed.</summary>
    Tuning,
}
