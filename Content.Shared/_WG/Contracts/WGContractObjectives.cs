using Content.Shared._WG.Encounters;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Contracts;

/// <summary>Carry one parcel to each of several stations in a single run.</summary>
public sealed partial class WGContractMailRun : WGContractObjective
{
    [DataField(required: true)]
    public EntProtoId Package;

    /// <summary>How many stations, rolled between the two.</summary>
    [DataField]
    public Vector2i Stops = new(3, 4);

    /// <summary>Pay added per stop.</summary>
    [DataField]
    public int PerStop;

    /// <summary>Pay added per kilometre of the whole route, board to last stop.</summary>
    [DataField]
    public int PerKilometre;
}

/// <summary>
/// Fly a crewmate within range of each of several points in open space, logging each. With a planet, a road sweep: the
/// points lie in order along one stretch of a world's roads, reached on foot or by a vehicle a crewmate drives.
/// </summary>
public sealed partial class WGContractSweep : WGContractObjective
{
    /// <summary>How many points, rolled between the two.</summary>
    [DataField]
    public Vector2i Points = new(3, 4);

    /// <summary>Metres from a point that count as logging it.</summary>
    [DataField]
    public float Range = 150f;

    /// <summary>Range from the contractor's station the points are placed at.</summary>
    [DataField]
    public float MinDistance = 2000f;

    [DataField]
    public float MaxDistance = 5000f;

    /// <summary>Pay added per point.</summary>
    [DataField]
    public int PerPoint;

    /// <summary>Road sweep: road tiles from one point to the next; a shorter road brings them closer.</summary>
    [DataField]
    public int RoadSpacing = 80;

    /// <summary>Road sweep: chance a reached point sets off an ambush.</summary>
    [DataField]
    public float AmbushChance;

    /// <summary>Road sweep: who ambushes; empty for the world's own wildlife, as many as the planet's hostiles.</summary>
    [DataField]
    public List<WGContractSpawn> Ambush = new();

    /// <summary>Road sweep: chance a reached point with no ambush turns up a cache.</summary>
    [DataField]
    public float CacheChance;

    /// <summary>Road sweep: what a cache turns up as.</summary>
    [DataField]
    public EntProtoId Cache = "WGContractRoadsideCache";
}

/// <summary>Destroy every target placed aboard a wreck, such as carp nests.</summary>
public sealed partial class WGContractClear : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    /// <summary>What must be destroyed.</summary>
    [DataField(required: true)]
    public WGContractSpawn Targets = default!;

    /// <summary>The objective line, given <c>done</c> and <c>count</c>; the nest or den line when unset.</summary>
    [DataField]
    public LocId? Objective;

    /// <summary>Hostile mobs placed aboard besides the targets.</summary>
    [DataField]
    public List<WGContractSpawn> Infestation = new();

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 5000f;

    [DataField]
    public float StationClearance = 2500f;
}

/// <summary>
/// Destroy one quarry already standing in the world, such as a wild hive, bound when posted. Its pay grows with what the
/// quarry is worth (<c>WGContractHuntWorthEvent</c>), followed while it is offered and fixed when taken, times the
/// hazard pay of the world it stands on.
/// </summary>
public sealed partial class WGContractHunt : WGContractObjective
{
    /// <summary>The component every quarry has.</summary>
    [DataField(required: true)]
    public string Component = string.Empty;

    /// <summary>The objective line, given the quarry's worth.</summary>
    [DataField(required: true)]
    public LocId Objective;

    /// <summary>Pay added per point of worth.</summary>
    [DataField]
    public int PerWorth;

    /// <summary>The least worth a quarry needs to be hunted; an offer whose quarry falls below it is withdrawn.</summary>
    [DataField]
    public int MinWorth = 1;

    /// <summary>The most worth paid for.</summary>
    [DataField]
    public int MaxWorth = 5;
}

/// <summary>Repair a derelict beacon: weld it whole and fit a power cell. It jumps away a while after.</summary>
public sealed partial class WGContractRepair : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    /// <summary>The broken device placed aboard.</summary>
    [DataField]
    public EntProtoId Device = "WGContractNavBeacon";

    /// <summary>Hostile mobs placed aboard.</summary>
    [DataField]
    public List<WGContractSpawn> Infestation = new();

    /// <summary>How long after the repair the derelict jumps away, once no one is aboard.</summary>
    [DataField]
    public TimeSpan Departure = TimeSpan.FromMinutes(10);

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 5000f;

    [DataField]
    public float StationClearance = 2500f;
}

/// <summary>Stand by a derelict terminal while it downloads, holding off waves of hostiles.</summary>
public sealed partial class WGContractDownload : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    [DataField]
    public EntProtoId Terminal = "WGContractDataTerminal";

    /// <summary>Time a crewmate must spend within range of the terminal.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(3);

    /// <summary>Metres from the terminal that keep the download running.</summary>
    [DataField]
    public float Range = 3f;

    /// <summary>Spawned aboard once the download starts, and again each <see cref="WaveInterval"/>.</summary>
    [DataField]
    public List<WGContractSpawn> Waves = new();

    [DataField]
    public TimeSpan WaveInterval = TimeSpan.FromSeconds(50);

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 5000f;

    [DataField]
    public float StationClearance = 2500f;
}

/// <summary>Board a stopped ship and inspect its marked cargo.</summary>
public sealed partial class WGContractInspect : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    /// <summary>The cargo to inspect, hidden aboard.</summary>
    [DataField]
    public EntProtoId Cargo = "WGContractSmuggledCargo";

    /// <summary>Its crew, hostile once boarded.</summary>
    [DataField]
    public List<WGContractSpawn> Crew = new();

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 5000f;

    [DataField]
    public float StationClearance = 2500f;
}

/// <summary>A salvage operation on one battle wreck: scan its anomalies, recover an item and tow the hull home.</summary>
public sealed partial class WGContractOperation : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    /// <summary>The item to recover and bring aboard the contractor's station.</summary>
    [DataField(required: true)]
    public EntProtoId Item;

    [DataField(required: true)]
    public List<EntProtoId> Anomalies = new();

    [DataField]
    public Vector2i Count = new(1, 2);

    [DataField]
    public List<WGContractSpawn> Infestation = new();

    /// <summary>Metres between the hull and the station that count as towed home.</summary>
    [DataField]
    public float Range = 150f;

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 4500f;

    [DataField]
    public float StationClearance = 2500f;
}

/// <summary>Carry buoys from the board and set one adrift in open space at each of several points.</summary>
public sealed partial class WGContractDeploy : WGContractObjective
{
    /// <summary>The buoy handed out, one per point.</summary>
    [DataField]
    public EntProtoId Buoy = "WGContractRelayBuoy";

    /// <summary>How many points, rolled between the two.</summary>
    [DataField]
    public Vector2i Points = new(2, 3);

    /// <summary>Metres from a point a buoy set adrift counts at.</summary>
    [DataField]
    public float Range = 100f;

    [DataField]
    public float MinDistance = 1500f;

    [DataField]
    public float MaxDistance = 4000f;

    /// <summary>Pay added per point.</summary>
    [DataField]
    public int PerPoint;
}

/// <summary>On foot: carry packages from the board to another contract pad on the same station and set them down on it.</summary>
public sealed partial class WGContractErrand : WGContractObjective
{
    /// <summary>What each package is.</summary>
    [DataField(required: true)]
    public EntProtoId Package;

    /// <summary>How many packages, rolled between the two.</summary>
    [DataField]
    public Vector2i Count = new(1, 1);

    /// <summary>Metres from the destination pad a package set down counts at.</summary>
    [DataField]
    public float Range = 1.5f;

    /// <summary>The nearest a destination pad may be to the board the job is taken at.</summary>
    [DataField]
    public float MinDistance = 20f;

    /// <summary>Pay added per package.</summary>
    [DataField]
    public int PerPackage;
}

/// <summary>On foot: vermin loose aboard the station the job is taken at; kill every one. Needs no contract pads.</summary>
public sealed partial class WGContractPests : WGContractObjective
{
    /// <summary>What gets loose, one picked for each.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Mobs = new();

    /// <summary>How many, rolled between the two.</summary>
    [DataField]
    public Vector2i Count = new(4, 6);

    /// <summary>Pay added for each.</summary>
    [DataField]
    public int PerPest;

    /// <summary>The nearest one may be let loose to the board the job is taken at, in metres.</summary>
    [DataField]
    public float MinDistance = 8f;
}

/// <summary>A first flight: be aboard a ship that is no contractor's station, flown clear of the board's station.</summary>
public sealed partial class WGContractLaunch : WGContractObjective
{
    /// <summary>Metres the ship must be from the board's station.</summary>
    [DataField]
    public float Distance = 500f;
}

/// <summary>A first landing: set foot on the ground of one of the sector's worlds.</summary>
public sealed partial class WGContractLanding : WGContractObjective;

/// <summary>Hold a point in open space for a while; raiders are sent against whoever arrives.</summary>
public sealed partial class WGContractPicket : WGContractObjective
{
    /// <summary>Sent once a crewmate reaches the point; one is picked when the offer is posted.</summary>
    [DataField(required: true)]
    public List<ProtoId<WGEncounterPrototype>> Encounters = new();

    /// <summary>Time a crewmate must spend within range of the point.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(6);

    /// <summary>Metres from the point that count as holding it.</summary>
    [DataField]
    public float Range = 400f;

    /// <summary>Metres from the point the raiders arrive at.</summary>
    [DataField]
    public float RaiderDistance = 900f;

    [DataField]
    public float MinDistance = 5000f;

    [DataField]
    public float MaxDistance = 8500f;

    [DataField]
    public float StationClearance = 2000f;

    /// <summary>How far outside the Lattice's ring of primary anchors the point is placed.</summary>
    [DataField]
    public float LatticeClearance = 3500f;
}
