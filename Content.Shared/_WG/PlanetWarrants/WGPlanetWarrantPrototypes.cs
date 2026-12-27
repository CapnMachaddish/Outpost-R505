using Content.Shared._NF.BountyContracts;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.NpcVehicleCrew;
using Content.Shared._WG.PlanetPois;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PlanetWarrants;

/// <summary>How many planetary warrants a world keeps posted. Its ID is the ID of the world's wgPlanetSurface.</summary>
[Prototype("wgPlanetWarrantWorld")]
public sealed partial class WGPlanetWarrantWorldPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Warrants posted at once, inclusive; rolled once a round.</summary>
    [DataField]
    public int MinWarrants = 2;

    [DataField]
    public int MaxWarrants = 3;

    /// <summary>How long after a warrant closes, or a search finds nothing to post, before another is posted.</summary>
    [DataField]
    public TimeSpan RepostDelay = TimeSpan.FromMinutes(10);

    /// <summary>What repairing the world's wrecked comms mast pays the crew that did it, inclusive, shared evenly.</summary>
    [DataField]
    public Vector2i RestorationBounty = new(25000, 45000);

    /// <summary>Standing with Colonial Development each player paid for the repair gains.</summary>
    [DataField]
    public int RestorationStanding = 200;

    /// <summary>How long after one paid repair before another on the world pays, so wrecking and repairing it pays once.</summary>
    [DataField]
    public TimeSpan RestorationCooldown = TimeSpan.FromMinutes(60);
}

/// <summary>
/// Something on the planets wanted dead: mobs of some prototypes, a camp's leader or a crewed vehicle, on some worlds,
/// for a bounty in a range.
/// </summary>
[Prototype("wgPlanetWarrantTarget")]
public sealed partial class WGPlanetWarrantTargetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The board entry's name; takes the target's own name as <c>$name</c>.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>The board entry's text; takes <c>$name</c>, <c>$world</c> and <c>$area</c>, the rough area it was seen in.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>The worlds it is wanted on.</summary>
    [DataField(required: true)]
    public List<ProtoId<WGPlanetWarrantWorldPrototype>> Worlds = new();

    /// <summary>Living mobs of these prototypes are wanted.</summary>
    [DataField]
    public List<EntProtoId> Entities = new();

    /// <summary>With none of <see cref="Entities"/> on the world, one is set down somewhere open on its ground to be hunted.</summary>
    [DataField]
    public bool Spawn;

    /// <summary>The leader of a camp of this kind is wanted.</summary>
    [DataField]
    public ProtoId<WGPlanetCampPrototype>? Camp;

    /// <summary>A vehicle driven by this crew is wanted, taken when its frame is destroyed or its whole crew is dead.</summary>
    [DataField]
    public ProtoId<WGVehicleCrewPrototype>? VehicleCrew;

    /// <summary>Bounty in thalers, inclusive, rounded down to 500.</summary>
    [DataField]
    public int MinBounty;

    [DataField]
    public int MaxBounty;

    /// <summary>Whose standing those paid gain.</summary>
    [DataField]
    public ProtoId<WGContractorPrototype> Contractor = "WGContractorCaelMarshals";

    /// <summary>Standing each player paid gains with <see cref="Contractor"/>.</summary>
    [DataField]
    public int Standing = 100;

    [DataField]
    public BountyContractCategory Category = BountyContractCategory.Criminal;
}
