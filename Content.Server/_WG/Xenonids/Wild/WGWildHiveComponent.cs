using Robust.Shared.Prototypes;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>
/// A wild hive's core. It gains a level as it ages, lays out eggs, resin and a pylon for each level while someone is
/// near, keeps a brood it refills one at a time, and leaves spoils by its level when destroyed.
/// </summary>
[RegisterComponent, Access(typeof(WGWildHiveSystem), typeof(WGWildHiveDirectorSystem))]
public sealed partial class WGWildHiveComponent : Component
{
    [DataField]
    public int Level = 1;

    [DataField]
    public int MaxLevel = 5;

    /// <summary>What each level adds to a hunt on the hive.</summary>
    [DataField]
    public int LevelWorth = 2;

    /// <summary>How long each level takes to grow.</summary>
    [DataField]
    public TimeSpan LevelTime = TimeSpan.FromMinutes(20);

    [ViewVariables]
    public TimeSpan NextLevel;

    /// <summary>Levels whose eggs and resin have been laid out.</summary>
    [ViewVariables]
    public int Grown;

    [DataField]
    public EntProtoId Egg = "WGXenoEggWild";

    [DataField]
    public int EggsPerLevel = 2;

    [DataField]
    public List<EntProtoId> Walls = new();

    [DataField]
    public int WallsPerLevel = 5;

    [DataField]
    public EntProtoId? Pylon;

    /// <summary>The level whose growth includes the pylon.</summary>
    [DataField]
    public int PylonLevel = 3;

    /// <summary>Whether the pylon found no room when its level was laid out, and is tried again at the next wake.</summary>
    [ViewVariables]
    public bool PylonPending;

    /// <summary>The castes it raises, each from a level on.</summary>
    [DataField]
    public List<WGWildHiveBrood> Brood = new();

    /// <summary>Brood kept besides one per level.</summary>
    [DataField]
    public int BroodBase = 1;

    /// <summary>Time without a loss before the next replacement.</summary>
    [DataField]
    public TimeSpan BroodInterval = TimeSpan.FromMinutes(8);

    [ViewVariables]
    public TimeSpan NextBrood;

    /// <summary>Whether this core is using the accelerated replacement schedule.</summary>
    [ViewVariables]
    public bool Maturing;

    /// <summary>Whether a loss has already started this replacement timer.</summary>
    [ViewVariables]
    public bool Replacing;

    /// <summary>How near a player must be for the hive to grow and its brood to come out.</summary>
    [DataField]
    public float WakeRange = 40f;

    /// <summary>How long after the last player leaves the brood goes back into the hive.</summary>
    [DataField]
    public TimeSpan SleepAfter = TimeSpan.FromMinutes(2);

    [ViewVariables]
    public TimeSpan LastWatched;

    /// <summary>Brood out in the world.</summary>
    [ViewVariables]
    public List<EntityUid> Residents = new();

    /// <summary>Brood kept inside while nobody is near, by prototype.</summary>
    [ViewVariables]
    public List<EntProtoId> Stored = new();

    [DataField]
    public EntProtoId Jelly = "WGXenoRoyalJellyJar";

    [DataField]
    public EntProtoId Chitin = "WGXenoChitinChunk";

    /// <summary>The surface pylon over the cavern mouth it grew by.</summary>
    [ViewVariables]
    public EntityUid? Marker;

    /// <summary>The site signal over the marker on the orbit layer, which puts the hive on the planet map.</summary>
    [ViewVariables]
    public EntityUid? Signal;

    /// <summary>The cavern mouth it grew by, as a tile index on both maps.</summary>
    [ViewVariables]
    public Vector2i? Mouth;
}

/// <summary>One caste a wild hive raises.</summary>
[DataDefinition]
public sealed partial class WGWildHiveBrood
{
    [DataField(required: true)]
    public EntProtoId Entity;

    [DataField]
    public int MinLevel = 1;

    [DataField]
    public float Weight = 1f;
}
