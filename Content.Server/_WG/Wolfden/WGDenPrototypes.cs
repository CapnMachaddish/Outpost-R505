using System.Numerics;
using Content.Shared.Decals;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden;

/// <summary>What stands in the middle of a hub, and what grows around it.</summary>
[Prototype("wgDenAnchor")]
public sealed partial class WGDenAnchorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public EntProtoId Entity;

    /// <summary>Tiles around it on which nobody can build.</summary>
    [DataField]
    public int Respect = 7;

    [DataField]
    public List<WGDenScatter> Around = new();
}

/// <summary>Things strewn around a point.</summary>
[DataDefinition]
public sealed partial class WGDenScatter
{
    [DataField]
    public List<EntProtoId> Things = new();

    [DataField]
    public List<ProtoId<DecalPrototype>> Decals = new();

    [DataField(required: true)]
    public int Count;

    /// <summary>The least and the most tiles from the point.</summary>
    [DataField(required: true)]
    public Vector2 Reach;
}

/// <summary>One way to furnish a thing that stands about in a hub (<c>wgHubForm</c>), such as a family's tent.</summary>
[Prototype("wgDenSite")]
public sealed partial class WGDenSitePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The kind it is, as the hub's form calls it.</summary>
    [DataField(required: true)]
    public string Kind = "";

    [DataField]
    public float Weight = 1f;

    /// <summary>The least room it needs, along its long side and its short one.</summary>
    [DataField]
    public Vector2i Room;

    [DataField(required: true)]
    public List<WGDenSiteThing> Things = new();

    /// <summary>Who is here where people live, and how many at most.</summary>
    [DataField]
    public EntityTableSelector? Folk;

    [DataField]
    public int MostFolk = 1;
}

[DataDefinition]
public sealed partial class WGDenSiteThing
{
    /// <summary>One of these.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Ids = new();

    /// <summary>Tiles from the middle of the site: along its long side, and across.</summary>
    [DataField]
    public Vector2 At;

    [DataField]
    public float Chance = 1f;
}