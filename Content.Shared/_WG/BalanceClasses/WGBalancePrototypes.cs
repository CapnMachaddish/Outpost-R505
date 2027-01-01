using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BalanceClasses;

/// <summary>How the arena's fighter uses the items of a group.</summary>
public enum WGBalanceUse : byte
{
    Melee,
    Gun,
}

/// <summary>Why an item has no measured strength and waits for a person to grade it.</summary>
public enum WGBalanceByHand : byte
{
    /// <summary>It was measured.</summary>
    None,
    /// <summary>It explodes, so where it lands counts for more than what it hits.</summary>
    Explodes,
    /// <summary>It throws whatever somebody puts in it.</summary>
    ThrowsAnything,
    /// <summary>It sprays a liquid, and the liquid does the work.</summary>
    Sprays,
    /// <summary>It comes without ammunition.</summary>
    NoAmmunition,
    /// <summary>It injects, binds, moves or changes somebody instead of hurting them.</summary>
    Special,
    /// <summary>The arena's fighter could not get it to work.</summary>
    WouldNotWork,
}

/// <summary>A kind of item that is compared with its own kind, such as melee weapons.</summary>
[Prototype("wgBalanceGroup")]
public sealed partial class WGBalanceGroupPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public WGBalanceUse Use;

    /// <summary>Components an item needs, all of them, to belong here.</summary>
    [DataField(required: true)]
    public HashSet<string> Components = new();

    /// <summary>Components that keep an item out.</summary>
    [DataField]
    public HashSet<string> Without = new();

    /// <summary>Tags an item needs, all of them, to belong here.</summary>
    [DataField]
    public HashSet<ProtoId<TagPrototype>> Tags = new();

    /// <summary>
    /// The situations this group is measured in, each with the seconds that count as strength 1. An item twice as fast
    /// has strength 2 there.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<WGBalanceSituationPrototype>, float> Situations = new();

    /// <summary>The situations fought first. An item far below the floor in all of these is spared the others.</summary>
    [DataField]
    public HashSet<ProtoId<WGBalanceSituationPrototype>> Screen = new();

    /// <summary>Strength below which an item is Not a Weapon and gets no class.</summary>
    [DataField(required: true)]
    public float Floor;

    /// <summary>The strength at which class 2 begins, then class 3, and so on. Changed only by hand.</summary>
    [DataField(required: true)]
    public List<float> Bands = new();

    /// <summary>
    /// Whether knocking a target out by its stamina counts as bringing it down. If not, only injury does.
    /// </summary>
    [DataField]
    public bool KnockoutsCount = true;

    /// <summary>How far past an edge an item has to be to leave the class it had, as a share of the edge.</summary>
    [DataField]
    public float Hysteresis = 0.1f;

    /// <summary>What a label adds to an item, in classes.</summary>
    [DataField]
    public Dictionary<string, float> Labels = new();

    /// <summary>Plain numbers of an item that add to it, in classes.</summary>
    [DataField]
    public List<WGBalanceTrait> Traits = new();

    /// <summary>The most labels and traits together move an item, in classes.</summary>
    [DataField]
    public float MaxAdjustment = 0.5f;

    /// <summary>Who holds the item in the arena.</summary>
    [DataField]
    public EntProtoId Fighter = "WGBalanceFighter";

    /// <summary>Who holds an item with this component instead, for items one species uses best.</summary>
    [DataField]
    public Dictionary<string, EntProtoId> Fighters = new();

    /// <summary>Components, on the item or its ammunition, that leave it to be graded by hand.</summary>
    [DataField]
    public Dictionary<string, WGBalanceByHand> ByHand = new();

    /// <summary>Components that change how an item fights.</summary>
    [DataField]
    public HashSet<string> Relevant = new();

    /// <summary>Components that count only on an item that has another one too: what is in a bottle matters if it injects.</summary>
    [DataField]
    public Dictionary<string, HashSet<string>> RelevantWith = new();

    /// <summary>Components that do not: looks, sounds, prices. Any component in neither list counts and is reported.</summary>
    [DataField]
    public HashSet<string> Ignored = new();

    /// <summary>Fields left out of a relevant component, by name, wherever they appear.</summary>
    [DataField]
    public HashSet<string> IgnoredFields = new();

    /// <summary>Seconds to swap a magazine, a power cell or a revolver's cylinder.</summary>
    [DataField]
    public float MagazineSeconds = 2f;
}

/// <summary>A number of an item that moves it within or between classes.</summary>
[DataDefinition]
public sealed partial class WGBalanceTrait
{
    [DataField(required: true)]
    public string Component = string.Empty;

    [DataField(required: true)]
    public string Field = string.Empty;

    /// <summary>What each point of the number is worth, in classes.</summary>
    [DataField(required: true)]
    public float Worth;
}

/// <summary>A fight the arena stages.</summary>
[Prototype("wgBalanceSituation")]
public sealed partial class WGBalanceSituationPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What an item is said to be best at when it does best here.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Tiles between the fighter and the target. A melee fighter steps up to arm's length first.</summary>
    [DataField]
    public float Distance = 2f;

    [DataField(required: true)]
    public EntProtoId Target;

    /// <summary>How many targets, side by side. The fight ends when the last one is down.</summary>
    [DataField]
    public int Targets = 1;

    /// <summary>What the target wears, by inventory slot. Made for the arena, never a real item.</summary>
    [DataField]
    public Dictionary<string, EntProtoId> Armor = new();

    /// <summary>Whether the target is anchored to the floor, as a wall is.</summary>
    [DataField]
    public bool Wall;

    [DataField]
    public bool Light = true;

    [DataField]
    public bool Gravity = true;

    /// <summary>Seconds after which the fight is stopped and judged by how far it got.</summary>
    [DataField]
    public float TimeLimit = 30f;
}

/// <summary>What a person decided about one or more items.</summary>
[Prototype("wgBalanceEntry")]
public sealed partial class WGBalanceEntryPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public List<EntProtoId> Items = new();

    /// <summary>
    /// Prototypes, abstract ones too, whose children this holds for. What is said about an item itself, or about a nearer
    /// parent, comes before it.
    /// </summary>
    [DataField]
    public List<string> Parents = new();

    /// <summary>
    /// True for a tool, container or piece of furniture that hits hard but is nobody's weapon: it keeps its numbers and
    /// gets no class. False makes an exception from a parent.
    /// </summary>
    [DataField]
    public bool? NotAWeapon;

    /// <summary>The class it should have. None leaves it in the class it measures at.</summary>
    [DataField]
    public int? Class;

    /// <summary>Joke, event and staff items: nothing ever changes them.</summary>
    [DataField]
    public bool LeaveAlone;

    /// <summary>Labels from its group.</summary>
    [DataField]
    public HashSet<string> Labels = new();

    /// <summary>A note for the people who work on balance.</summary>
    [DataField]
    public string Note = string.Empty;
}

/// <summary>What the arena measured, one row for items that fight the same. Written by the arena.</summary>
[Prototype("wgBalanceResult")]
public sealed partial class WGBalanceResultPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<WGBalanceGroupPrototype> Group;

    /// <summary>Every weapon this row stands for.</summary>
    [DataField]
    public List<EntProtoId> Items = new();

    /// <summary>Items that fight the same, but that a person said are no weapons. The class isn't theirs.</summary>
    [DataField]
    public List<EntProtoId> NotWeapons = new();

    /// <summary>Changes when the item, its ammunition or the rules of the arena do.</summary>
    [DataField]
    public string Hash = string.Empty;

    /// <summary>
    /// Seconds to bring the target down in each situation. Above the situation's time limit it never did, and the number
    /// is worked out from how far it got.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<WGBalanceSituationPrototype>, float> Seconds = new();

    /// <summary>
    /// The same by injury alone, only for situations where a knockout by stamina came first.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<WGBalanceSituationPrototype>, float> InjurySeconds = new();

    /// <summary>Whether it does best by knocking its target out.</summary>
    [DataField]
    public bool Stuns;

    [DataField]
    public float Strength;

    /// <summary>1 to 5, or 0 for Not a Weapon.</summary>
    [DataField]
    public int Class;

    [DataField]
    public ProtoId<WGBalanceSituationPrototype>? BestAt;

    /// <summary>An item of the same class that beats this one in every situation.</summary>
    [DataField]
    public EntProtoId? OutclassedBy;

    /// <summary>Why it was not measured. The class then comes from a person.</summary>
    [DataField]
    public WGBalanceByHand ByHand;
}
