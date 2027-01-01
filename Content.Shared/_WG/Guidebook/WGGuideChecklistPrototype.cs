using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Guidebook;

/// <summary>A list of guide pages to read in order, shown on the guidebook's home page with a tick per page read.</summary>
[Prototype("wgGuideChecklist")]
public sealed partial class WGGuideChecklistPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The heading above the list.</summary>
    [DataField(required: true)]
    public LocId Title;

    /// <summary>The pages, in reading order.</summary>
    [DataField(required: true)]
    public List<ProtoId<GuideEntryPrototype>> Entries = new();
}
