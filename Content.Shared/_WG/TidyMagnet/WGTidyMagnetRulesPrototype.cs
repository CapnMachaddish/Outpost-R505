using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.TidyMagnet;

/// <summary>What a tidy magnet does with an item.</summary>
public enum WGTidyAction : byte
{
    /// <summary>Leaves it where it lies.</summary>
    Leave,
    /// <summary>Brings it to the magnet's target.</summary>
    Pile,
    /// <summary>Puts it straight into the disposal unit; piles it up while there is none with room.</summary>
    Dispose,
    /// <summary>Destroys it where it lies.</summary>
    Laser,
}

/// <summary>
/// What tidy magnets do with which items. The rules are read from the top, and the first one that fits an item decides.
/// An item no rule fits is left alone. No rule reaches the items no tidy magnet ever takes, such as bodies, live
/// explosives and objectives.
/// </summary>
[Prototype("wgTidyMagnetRules")]
public sealed partial class WGTidyMagnetRulesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<WGTidyRule> Rules = new();

    /// <summary>
    /// Whether a full pile may send away things nothing gives a price, once nothing priced is left to send. Trash and what
    /// a rule sends straight to disposal go either way.
    /// </summary>
    [DataField]
    public bool UnpricedOverflow;
}

/// <summary>One rule: it fits an item that meets every condition it names.</summary>
[DataDefinition]
public sealed partial class WGTidyRule
{
    [DataField(required: true)]
    public WGTidyAction Action;

    /// <summary>For Pile: whether the item may be sent to a disposal unit when the pile is full.</summary>
    [DataField]
    public bool Overflow = true;

    /// <summary>For Pile: an item nothing gives a price counts as worth 0, whatever unpricedOverflow says.</summary>
    [DataField]
    public bool UnpricedIsZero;

    /// <summary>Tags or components of which the item has one.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Tags or components of which the item has none.</summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>The item is one of these prototypes.</summary>
    [DataField]
    public HashSet<EntProtoId>? Prototypes;

    /// <summary>The item is of at least one of these kinds.</summary>
    [DataField]
    public WGTidyKinds Kinds = WGTidyKinds.None;

    /// <summary>The item is of no other kind than these.</summary>
    [DataField]
    public WGTidyKinds OnlyKinds = WGTidyKinds.None;

    /// <summary>The item is worth at least this, in thalers, with everything in it.</summary>
    [DataField]
    public float? MinPrice;

    /// <summary>The item is worth at most this, in thalers, with everything in it.</summary>
    [DataField]
    public float? MaxPrice;

    /// <summary>Whether there are other items inside it.</summary>
    [DataField]
    public bool? HoldsItems;

    /// <summary>
    /// Whether it is used up: nothing inside it, no liquid or ammunition left, not sealed, not written on, no light left.
    /// </summary>
    [DataField]
    public bool? UsedUp;
}
