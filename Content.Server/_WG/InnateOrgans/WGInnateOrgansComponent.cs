using Content.Shared._WG.InnateOrgans;

namespace Content.Server._WG.InnateOrgans;

/// <summary>The organs picked for a character, and which it has. Kept so a later profile load doesn't regrow one lost in play.</summary>
[RegisterComponent]
public sealed partial class WGInnateOrgansComponent : Component
{
    [ViewVariables]
    public List<WGOrganPick> Picks = new();

    /// <summary>The organ built for each slot.</summary>
    [ViewVariables]
    public Dictionary<string, EntityUid> Organs = new();

    /// <summary>Slots whose organ was cut out or came off with its limb.</summary>
    [ViewVariables]
    public HashSet<string> Lost = new();
}

/// <summary>Which organs gave a body each component they grant.</summary>
[RegisterComponent]
public sealed partial class WGOrganGrantsComponent : Component
{
    /// <summary>The organs behind each granted component, by the component's name.</summary>
    [ViewVariables]
    public Dictionary<string, HashSet<EntityUid>> Sources = new();
}

/// <summary>Raised on an organ made for a pick, before it goes in the body.</summary>
[ByRefEvent]
public readonly record struct InnateOrganBuiltEvent(WGOrganPick Pick);

/// <summary>Raised on an organ when it starts or stops working in a body, which may be on its way out.</summary>
[ByRefEvent]
public readonly record struct InnateOrganWorkingEvent(EntityUid Body, bool Working);
