using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Guidebook;

/// <summary>
/// What guide entries can't say about the guidebook's contents tree themselves: entries with no row, and icons for
/// entries other modules own. The tree's shape comes from each entry's <c>children</c> and <c>priority</c>. IDs are
/// plain strings so a layout can name an entry another module adds; an ID with no entry is skipped.
/// </summary>
[Prototype("wgGuideLayout")]
public sealed partial class WGGuideLayoutPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Entries that get no row. Their children go with them.</summary>
    [DataField]
    public List<string> Hide = new();

    /// <summary>Icons for entries whose prototypes live in other modules, used when the entry sets none itself.</summary>
    [DataField]
    public Dictionary<string, SpriteSpecifier> Icons = new();
}
