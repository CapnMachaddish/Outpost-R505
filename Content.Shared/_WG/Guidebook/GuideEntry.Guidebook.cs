using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Guidebook;

public partial class GuideEntry
{
    /// <summary>Icon beside the entry in the contents tree, search results and links.</summary>
    [DataField]
    public SpriteSpecifier? Icon;

    /// <summary>Entries offered as further reading from this one.</summary>
    [DataField]
    public List<ProtoId<GuideEntryPrototype>> Related = new();

    /// <summary>Words search matches this entry on besides its name and text.</summary>
    [DataField]
    public List<string> Keywords = new();

    /// <summary>Whether mentions of this entry's title on other pages become links to it.</summary>
    [DataField]
    public bool AutoLink = true;
}
