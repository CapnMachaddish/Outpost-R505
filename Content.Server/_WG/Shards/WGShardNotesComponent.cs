using Content.Shared.Hands.Components;

namespace Content.Server._WG.Shards;

/// <summary>
/// What a body, or something in one, knows only while it is in memory. Put on before a zone is saved, and taken off again
/// once it is loaded and everything is back in its place.
/// </summary>
[RegisterComponent, Access(typeof(WGShardSystem))]
public sealed partial class WGShardNotesComponent : Component
{
    /// <summary>What its components point at within the same body, such as the button of an ability. By component and field.</summary>
    [DataField]
    public Dictionary<string, EntityUid> Links = new();

    /// <summary>Its hands, in their order.</summary>
    [DataField]
    public List<WGShardHandNote> Hands = new();

    [DataField]
    public string? ActiveHand;

    /// <summary>For the button of an ability that isn't ready yet: how long ago it was used, and how long it still takes.</summary>
    [DataField]
    public TimeSpan Cooled;

    [DataField]
    public TimeSpan Cooling;
}

[DataDefinition]
public sealed partial class WGShardHandNote
{
    [DataField(required: true)]
    public string Name = "";

    [DataField]
    public HandLocation Location;
}