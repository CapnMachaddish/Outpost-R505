using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards.Gates;

/// <summary>Something one can have in mind when going through a gate. Whoever holds the right thing thinks of it.</summary>
[Prototype("wgThought")]
public sealed partial class WGThoughtPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What to hold.</summary>
    [DataField(required: true)]
    public EntityWhitelist Held = new();

    /// <summary>Where a thing makes one think of more than one thing, the higher one counts.</summary>
    [DataField]
    public int Priority;

    /// <summary>Whether it is about other people, and can lead to a zone that some are in.</summary>
    [DataField]
    public bool OfPeople;
}

/// <summary>What can be behind a gate nobody has been through yet.</summary>
[Prototype("wgGateTable")]
public sealed partial class WGGateTablePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<WGGateChoice> Choices = new();
}

[DataDefinition]
public sealed partial class WGGateChoice
{
    [DataField(required: true)]
    public ProtoId<WGShardKindPrototype> Kind;

    [DataField]
    public float Weight = 1f;

    /// <summary>Thoughts that make it likelier (<c>wg.shards.thought_pull</c>).</summary>
    [DataField]
    public List<ProtoId<WGThoughtPrototype>> Thoughts = new();
}

/// <summary>The gates of a kind of zone.</summary>
[DataDefinition]
public sealed partial class WGGateLayout
{
    /// <summary>What can be behind them.</summary>
    [DataField(required: true)]
    public ProtoId<WGGateTablePrototype> Table;

    [DataField]
    public int Count = 3;

    [DataField]
    public EntProtoId Gate = "WGGateArch";

    /// <summary>One more, unlike the others. Where it leads is for the game mode to say.</summary>
    [DataField]
    public EntProtoId? Marked = "WGGateMarked";

    /// <summary>Whether somebody here who thinks of people can be led to a zone that some are in.</summary>
    [DataField]
    public bool ToPeople = true;

    /// <summary>Stands where somebody came in, and leads nowhere.</summary>
    [DataField]
    public EntProtoId Arrival = "WGGateArrival";
}