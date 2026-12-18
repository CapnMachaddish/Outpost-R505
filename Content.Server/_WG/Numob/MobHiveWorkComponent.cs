using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>What a mob doing hive work is at (<see cref="MobHiveWorkSystem"/>).</summary>
public enum MobHiveTask : byte
{
    None,

    /// <summary>Repairing a damaged hive structure by hand.</summary>
    Repair,

    /// <summary>Planting a weed node on a bare tile.</summary>
    Weeds,

    /// <summary>Secreting a resin wall in the ring round home.</summary>
    Wall,

    /// <summary>Resting on weeds to heal.</summary>
    Rest,

    /// <summary>Giving plasma to a xeno that is low.</summary>
    Plasma,
}

/// <summary>
/// Keeps the hive round the mob's home with its own player actions while it is calm: repairs damaged hive
/// structures, plants weeds within <see cref="WeedRange"/> of home, secretes resin walls in a ring round home up to
/// <see cref="WallCap"/>, rests on weeds when hurt and gives plasma to xenos low on it. A task whose action the mob
/// lacks is skipped.
/// </summary>
[RegisterComponent]
public sealed partial class MobHiveWorkComponent : Component
{
    /// <summary>How far from home the mob plants weeds, in tiles, so a hive never spreads over the whole map.</summary>
    [DataField]
    public float WeedRange = 12f;

    /// <summary>The ring round home resin walls go in.</summary>
    [DataField]
    public float WallMin = 4f;

    [DataField]
    public float WallMax = 6f;

    /// <summary>How many resin walls the ring holds before the mob stops adding them.</summary>
    [DataField]
    public int WallCap = 10;

    /// <summary>The mob's own actions each task uses.</summary>
    [DataField]
    public EntProtoId WeedsAction = "ActionXenoPlantWeeds";

    [DataField]
    public EntProtoId WallAction = "ActionXenoSecreteStructure";

    [DataField]
    public EntProtoId PlasmaAction = "ActionXenoTransferPlasma";

    /// <summary>The structure the mob secretes as a wall.</summary>
    [DataField]
    public EntProtoId Wall = "WallXenoResin";

    /// <summary>How far the mob looks for a damaged hive structure or a xeno low on plasma.</summary>
    [DataField]
    public float SearchRange = 12f;

    /// <summary>Plasma the mob keeps for a fight: work that would spend it below this waits.</summary>
    [DataField]
    public float PlasmaReserve = 150f;

    /// <summary>What a task costs in plasma, beside the reserve.</summary>
    [DataField]
    public float WeedsCost = 75f;

    [DataField]
    public float WallCost = 120f;

    /// <summary>A xeno below this share of its plasma is given some.</summary>
    [DataField]
    public float PlasmaLow = 0.3f;

    /// <summary>How hurt, 0 to 1, the mob rests at, and how hurt it gets up again at.</summary>
    [DataField]
    public float RestAbove = 0.2f;

    [DataField]
    public float RestUntil = 0.02f;

    /// <summary>How long a do-after task such as a repair is waited on.</summary>
    [DataField]
    public TimeSpan RepairTime = TimeSpan.FromSeconds(11);

    [DataField]
    public TimeSpan BuildTime = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan PlasmaTime = TimeSpan.FromSeconds(3);

    /// <summary>How long a spot or thing a task failed on is left alone.</summary>
    [DataField]
    public TimeSpan FailWait = TimeSpan.FromSeconds(30);

    /// <summary>How often a mob with no task looks for one.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    /// <summary>How many random tiles one look tries for weeds or a wall.</summary>
    [DataField]
    public int Samples = 12;

    [ViewVariables]
    public MobHiveTask Task;

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public EntityCoordinates Spot = EntityCoordinates.Invalid;

    /// <summary>When the action the mob started, such as a do-after, is over.</summary>
    [ViewVariables]
    public TimeSpan BusyUntil;

    [ViewVariables]
    public bool Started;

    [ViewVariables]
    public int Revision;

    [ViewVariables]
    public TimeSpan NextCheck;
}
