using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>How a kind of ore rings when a dwarf knocks on the rock around it. Only ores listed in one count as a vein.</summary>
[Prototype("wgOreRing")]
public sealed partial class WGOreRingPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What the dwarf hears, as part of the line about a vein.</summary>
    [DataField(required: true)]
    public LocId Sound;

    /// <summary>The stacks these ores come out of the rock as.</summary>
    [DataField(required: true)]
    public List<ProtoId<StackPrototype>> Stacks = new();
}
