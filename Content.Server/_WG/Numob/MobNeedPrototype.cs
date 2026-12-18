using Content.Shared.Tools;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// Something a mob has to get done, such as opening a dead door, and the means that do it, described by what a thing
/// does rather than what it is. <see cref="MobNeedSystem"/> picks the cheapest means the mob can have.
/// </summary>
[Prototype("mobNeed")]
public sealed partial class MobNeedPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The ways to meet the need. Each is weighed by its cost plus the walk to the item.</summary>
    [DataField(required: true)]
    public List<MobNeedMeans> Means = new();

    /// <summary>How an item is checked against the thing the need is about, if at all.</summary>
    [DataField]
    public MobNeedFit Fit = MobNeedFit.None;
}

/// <summary>One way to meet a need: an item that does it, or the mob's bare hands.</summary>
[DataDefinition]
public sealed partial class MobNeedMeans
{
    /// <summary>What an item has to be. Required unless <see cref="Bare"/>.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Tool qualities, any one of which the item needs.</summary>
    [DataField]
    public List<ProtoId<ToolQualityPrototype>> Qualities = new();

    /// <summary>Done with nothing in hand, such as a door pried open by hand.</summary>
    [DataField]
    public bool Bare;

    /// <summary>What the means costs, in tiles walked: a slow bare-hand pry costs more than a short walk to a tool.</summary>
    [DataField]
    public float Cost;
}

/// <summary>How an item is checked against the target of a need.</summary>
public enum MobNeedFit : byte
{
    /// <summary>Any item the means passes does.</summary>
    None,

    /// <summary>The item has one of the tool qualities the target's repair takes.</summary>
    Repair,

    /// <summary>The target machine burns or takes the item as fuel.</summary>
    Fuel,

    /// <summary>The item holds a reagent the target reacts to on touch, such as water on a fire.</summary>
    Touch,

    /// <summary>
    /// The item pries the target door as it is: a powered door takes a tool that pries powered doors, and bare hands
    /// do only for one with no power.
    /// </summary>
    Pry,
}
