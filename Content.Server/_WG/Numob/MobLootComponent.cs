using Content.Shared.EntityTable;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// Makes a mob gather items into its own bags once the fight is over: off downed and dead hostiles, off the floor
/// and out of the storage on its home grid.
/// </summary>
[RegisterComponent]
public sealed partial class MobLootComponent : Component
{
    /// <summary>What the mob takes, most wanted first. LootBodies and LootArea get it from LootWants.</summary>
    [DataField]
    public List<MobWant> Wants = new();

    /// <summary>Whether the mob takes items off downed and dead hostiles (the LootBodies trait).</summary>
    [DataField]
    public bool Bodies;

    /// <summary>Whether the mob picks up items lying on the floor.</summary>
    [DataField]
    public bool Floor;

    /// <summary>Whether the mob takes items out of storage on its home grid.</summary>
    [DataField]
    public bool Storage;

    /// <summary>How far the mob looks for a body or a floor item.</summary>
    [DataField]
    public float Range = 8f;

    /// <summary>How far the mob goes to storage on its home grid.</summary>
    [DataField]
    public float StorageRange = 30f;

    /// <summary>Time between two items taken from a body.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1.5);

    /// <summary>Takes an item a body wears or holds no faster than a strip of it would be.</summary>
    [DataField]
    public bool StripTime = true;

    /// <summary>The most items the mob takes from one body.</summary>
    [DataField]
    public int MaxItems = 6;

    /// <summary>Time between two looks for a body or a floor item.</summary>
    [DataField]
    public TimeSpan ScanInterval = TimeSpan.FromSeconds(2);

    /// <summary>Time between two looks through storage.</summary>
    [DataField]
    public TimeSpan StorageScanInterval = TimeSpan.FromSeconds(10);

    /// <summary>Starts for one body or item that never reach it before the mob is done with it.</summary>
    [DataField]
    public int SeekTries = 3;

    /// <summary>The shortest time between two starts for the same body or item.</summary>
    [DataField]
    public TimeSpan SeekGap = TimeSpan.FromSeconds(3);

    /// <summary>The body or item the mob last set out for, how many times in a row, and when.</summary>
    public EntityUid? Seeking;
    public int SeekCount;
    public TimeSpan LastSeek;

    /// <summary>The body the mob means to loot.</summary>
    [ViewVariables]
    public EntityUid? Body;

    /// <summary>The floor or stored item the mob means to take.</summary>
    [ViewVariables]
    public EntityUid? Item;

    /// <summary>How many items the mob has taken from <see cref="Body"/>.</summary>
    [ViewVariables]
    public int Taken;

    /// <summary>When the mob next looks for a body or a floor item.</summary>
    [ViewVariables]
    public TimeSpan NextScan;

    /// <summary>When the mob next looks through storage.</summary>
    [ViewVariables]
    public TimeSpan NextStorageScan;

    /// <summary>When the mob may take its next item.</summary>
    [ViewVariables]
    public TimeSpan NextTake;

    /// <summary>The item on a body the mob is taking now.</summary>
    [ViewVariables]
    public EntityUid? Pending;

    /// <summary>Bodies the mob is done with, and items it dropped or could not take.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Done = new();
}

/// <summary>One kind of item a mob wants and how many of it.</summary>
[DataDefinition]
public sealed partial class MobWant
{
    /// <summary>The items this entry covers.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Spawn tables whose items this entry also covers, such as the salvage treasure tables.</summary>
    [DataField]
    public List<ProtoId<EntityTablePrototype>> Tables = new();

    /// <summary>How many the mob carries before it stops wanting more. A stack counts as one.</summary>
    [DataField]
    public int Max = int.MaxValue;
}
