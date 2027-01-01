using Content.Shared._Mono.Company;
using Content.Shared._WG.ShipCommand;
using Content.Shared._WG.Encounters;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Contracts;

/// <summary>Who posts contracts on the board: a station or company, with the stations it works from.</summary>
[Prototype("wgContractor")]
public sealed partial class WGContractorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>One line on who they are, shown on the board's reputation tab.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>Who the work is really for, such as a faction or company, shown with every contract it posts.</summary>
    [DataField(required: true)]
    public LocId Employer;

    [DataField]
    public Color Color = Color.White;

    /// <summary>Game maps it works from; the first in the round is home.</summary>
    [DataField(required: true)]
    public List<string> Stations = new();

    /// <summary>How many offers it keeps on the board at once.</summary>
    [DataField]
    public int Offers = 3;

    /// <summary>Order on the board's reputation tab.</summary>
    [DataField]
    public int Order;

    /// <summary>Which boards post its offers, by <c>WGContractBoardComponent.Board</c>.</summary>
    [DataField]
    public string Board = WGContractBoards.Central;

    /// <summary>Only members of these companies may take its contracts; empty for anyone.</summary>
    [DataField]
    public List<ProtoId<CompanyPrototype>> Companies = new();

    /// <summary>Whether materials delivered on its supply contracts go into the destination station's silo first.</summary>
    [DataField]
    public bool StockSilo;

    /// <summary>Standing points a character's bad standing recovers toward neutral each round they play; good standing does not fade.</summary>
    [DataField]
    public int Drift = 100;

    /// <summary>Services at its home station whose prices its ranks change: a discount, a surcharge, or refusal.</summary>
    [DataField]
    public List<WGShipServiceKind> HomeServices = new();

    /// <summary>Services its ranks are given a discount on wherever they are sold.</summary>
    [DataField]
    public List<WGShipServiceKind> TradeServices = new();

    /// <summary>Whether its station turns away a rank that refuses service; if not, that rank pays its surcharge instead.</summary>
    [DataField]
    public bool Refuses = true;

    /// <summary>Hulls its shipyards sell only to those with this much standing with it, by vessel id.</summary>
    [DataField]
    public Dictionary<string, int> Hulls = new();
}

public static class WGContractBoards
{
    /// <summary>The public board at Caelestinus Central.</summary>
    public const string Central = "Central";

    /// <summary>A board on a planet: every contractor's planetside offers for its own world.</summary>
    public const string Planetside = "Planetside";
}

/// <summary>A contract template; offers rolled from it fix their pay and ends when posted.</summary>
[Prototype("wgContract")]
public sealed partial class WGContractPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<WGContractorPrototype> Contractor;

    [DataField(required: true)]
    public WGContractCategory Category;

    /// <summary>Risk from 1 (anyone in a shuttle) to 5 (a crewed, armed ship); higher tiers need standing with the contractor.</summary>
    [DataField]
    public int Tier = 1;

    /// <summary>Takes $contractor, $destination, $origin, $count, $goods and $target.</summary>
    [DataField(required: true)]
    public LocId Title;

    /// <summary>Same arguments as <see cref="Title"/>.</summary>
    [DataField(required: true)]
    public LocId Briefing;

    /// <summary>Base pay, rolled between the two; objectives may add to it.</summary>
    [DataField(required: true)]
    public Vector2i Reward;

    /// <summary>Collateral taken on accepting, returned with the pay. Lost on failure or abandoning.</summary>
    [DataField]
    public int Deposit;

    /// <summary>Minutes to finish it once accepted.</summary>
    [DataField]
    public float Minutes = 45f;

    [DataField]
    public float Weight = 1f;

    /// <summary>Fewest players in the round before it is offered.</summary>
    [DataField]
    public int MinPlayers;

    /// <summary>Crew members in the round the holder's crew needs to take it; its pay is sized for that many.</summary>
    [DataField]
    public int MinCrew = 1;

    /// <summary>Share of the pay added for each crewmate in the round past <see cref="MinCrew"/>, up to four.</summary>
    [DataField]
    public float CrewBonus;

    [DataField(required: true)]
    public WGContractObjective Objective = default!;

    /// <summary>Standing lost with other contractors on completing it, for work against their interests.</summary>
    [DataField]
    public Dictionary<ProtoId<WGContractorPrototype>, int> Harms = new();

    /// <summary>Optional extras listed on the offer, each paying its share more when met.</summary>
    [DataField]
    public List<WGContractBonus> Bonuses = new();

    /// <summary>Complications, one of which may be rolled in secret when it is taken.</summary>
    [DataField]
    public List<WGContractTwist> Twists = new();

    /// <summary>Someone who would take the delivery instead, for more pay and at a cost in the client's standing.</summary>
    [DataField]
    public WGContractRivalBuyer? Rival;

    /// <summary>A target found by sightings that narrow over time, instead of a waypoint from the start.</summary>
    [DataField]
    public WGContractClues? Clues;

    /// <summary>Faction credits handed to the holder on completing it, on top of the pay.</summary>
    [DataField]
    public int Credits;

    /// <summary>Heat for each crew member on a completed illicit job, in street value.</summary>
    [DataField]
    public int Heat;

    /// <summary>Public response posted only while this private operation is live.</summary>
    [DataField]
    public ProtoId<WGContractPrototype>? Response;

    /// <summary>Client that cuts ties with identified participants.</summary>
    [DataField]
    public ProtoId<WGContractorPrototype>? Victim;

    /// <summary>The stacked entity <see cref="Credits"/> are paid in.</summary>
    [DataField]
    public EntProtoId? CreditEntity;

    /// <summary>One physical prize for the holder, independent of crew size.</summary>
    [DataField]
    public EntProtoId? Prize;

    /// <summary>Whether finishing it leaves the contractor owing each of the crew a favour, for work that pays little.</summary>
    [DataField]
    public bool Favour;

    /// <summary>Items the taker must be carrying to accept it, such as a tow kit.</summary>
    [DataField]
    public List<WGContractRequirement> Requires = new();

    /// <summary>Game presets it is never offered in.</summary>
    [DataField]
    public List<string> ExcludePresets = new();

    /// <summary>A contract offered only to the crew that finished this one, as the next link of a chain.</summary>
    [DataField]
    public ProtoId<WGContractPrototype>? FollowUp;
}

/// <summary>An item the taker must carry: an entity prototype or one of its children, or anything with a tag.</summary>
[DataDefinition, Serializable]
public sealed partial class WGContractRequirement
{
    [DataField]
    public EntProtoId? Entity;

    [DataField]
    public ProtoId<TagPrototype>? Tag;

    /// <summary>What the board calls it.</summary>
    [DataField(required: true)]
    public LocId Name;
}

public enum WGContractCategory : byte
{
    /// <summary>Hand-carried parcels between stations.</summary>
    Delivery,

    /// <summary>Crates that need a ship's hold.</summary>
    Hauling,

    /// <summary>Goods the contractor wants bought, made or found, packed in a contract parcel.</summary>
    Supply,

    /// <summary>Raw ore packed in a contract parcel.</summary>
    Mining,

    /// <summary>A ship to be destroyed.</summary>
    Bounty,

    /// <summary>Something to recover from a wreck.</summary>
    Salvage,

    /// <summary>An NPC ship to see safely to its destination.</summary>
    Escort,

    /// <summary>Anomalies to survey aboard a derelict.</summary>
    Science,

    /// <summary>Surface work. Reserved: no objective uses it yet.</summary>
    Planetary,

    /// <summary>Odd jobs done on foot aboard the station the board stands on.</summary>
    Errand,

    /// <summary>Story chapters. No template uses it: the board lists every chapter under it as well as its own category.</summary>
    Story,
}

/// <summary>Where a contract sends its holder, for the board's location line.</summary>
public enum WGContractSite : byte
{
    Station,
    Space,

    /// <summary>A site on one of the sector's worlds.</summary>
    Planet,
}

/// <summary>What a contract asks for. Each kind has its own handling in the server's contract system.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class WGContractObjective
{
    /// <summary>Set on a wreck objective to run it at a site on one of the sector's worlds instead.</summary>
    [DataField]
    public WGContractPlanet? Planet;
}

/// <summary>Contest a live operation on its original target, without spawning another encounter.</summary>
public sealed partial class WGContractResponse : WGContractObjective
{
}

/// <summary>Sell manifest-sealed NPC freight to the fence at the Filthy Grail.</summary>
public sealed partial class WGContractFence : WGContractObjective
{
    /// <summary>Only freight from a specific shipment already under way qualifies.</summary>
    [DataField]
    public bool Diversion;

    /// <summary>Number of distinct sealed crates required.</summary>
    [DataField]
    public int Count = 1;
}

public enum WGContractEnd : byte
{
    /// <summary>The contractor's own station.</summary>
    Contractor,

    /// <summary>The contract board at Caelestinus Central.</summary>
    Board,

    /// <summary>Another contractor's station, from <see cref="WGContractCourier.Destinations"/> or any.</summary>
    Other,
}

/// <summary>Carry sealed packages from one end to the other.</summary>
public sealed partial class WGContractCourier : WGContractObjective
{
    /// <summary>A living player outside the job must take the parcel in hand at the destination.</summary>
    [DataField]
    public bool HandDelivery;

    [DataField(required: true)]
    public EntProtoId Package;

    /// <summary>How many packages, rolled between the two.</summary>
    [DataField]
    public Vector2i Count = new(1, 1);

    [DataField]
    public WGContractEnd From = WGContractEnd.Board;

    [DataField]
    public WGContractEnd To = WGContractEnd.Contractor;

    /// <summary>For an end of <see cref="WGContractEnd.Other"/>: the contractors whose stations it may be. Empty for any.</summary>
    [DataField]
    public List<ProtoId<WGContractorPrototype>> Destinations = new();

    /// <summary>Pay added per package.</summary>
    [DataField]
    public int PerPackage;

    /// <summary>Pay added per kilometre between the two ends.</summary>
    [DataField]
    public int PerKilometre;
}

/// <summary>Fill a contract parcel with goods and bring it onto the contractor's station.</summary>
public sealed partial class WGContractSupply : WGContractObjective
{
    [DataField(required: true)]
    public List<WGContractGoods> Goods = new();

    /// <summary>Lines of <see cref="Goods"/> picked per offer, at random; zero for all.</summary>
    [DataField]
    public int Pick;

    [DataField]
    public EntProtoId Crate = "WGContractManifestParcel";

    /// <summary>Pay added as a multiple of the goods' market value, so the work beats selling them.</summary>
    [DataField]
    public float Premium = 1.25f;

    /// <summary>Most the goods add to the pay; unset, the top base pay.</summary>
    [DataField]
    public int? GoodsCap;

    /// <summary>Pay added per kilometre from the board to the station.</summary>
    [DataField]
    public int PerKilometre;

    /// <summary>
    /// A chain link that builds on the last link's planet site: delivered there, at an outpost pad, or at a cargo hub on
    /// that world, as well as at the contractor's station.
    /// </summary>
    [DataField]
    public bool Outpost;
}

/// <summary>A supply line: a stack, entity, tag or component, and how many.</summary>
[DataDefinition, Serializable]
public sealed partial class WGContractGoods
{
    [DataField]
    public ProtoId<StackPrototype>? Stack;

    [DataField]
    public EntProtoId? Entity;

    /// <summary>Require this specific item, excluding variants and equivalent flatpacks.</summary>
    [DataField]
    public bool Exact;

    [DataField]
    public ProtoId<TagPrototype>? Tag;

    /// <summary>Solution to check for a consumable item on the manifest.</summary>
    [DataField]
    public string? Solution;

    /// <summary>Minimum amount of each reagent the item must still contain.</summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2>? Reagents;

    /// <summary>Any entity with this component, by its registered name, such as AnomalyCore.</summary>
    [DataField]
    public string? Component;

    /// <summary>Any full magazine, speed loader or ammunition box of any calibre; guns don't count.</summary>
    [DataField]
    public bool Ammo;

    /// <summary>What the manifest calls it; left out, the stack's or entity's name.</summary>
    [DataField]
    public LocId? Name;

    [DataField]
    public Vector2i Count = new(1, 1);

    /// <summary>Market value of one, for a tag line or to override the estimate.</summary>
    [DataField]
    public int? Value;
}

/// <summary>Destroy an encounter's ships.</summary>
public sealed partial class WGContractBounty : WGContractObjective
{
    [DataField(required: true)]
    public List<ProtoId<WGEncounterPrototype>> Encounters = new();

    /// <summary>Range from the contractor's station the target is placed at.</summary>
    [DataField]
    public float MinDistance = 6000f;

    [DataField]
    public float MaxDistance = 10000f;

    /// <summary>How far the target must be from every station, the contractor's included.</summary>
    [DataField]
    public float StationClearance = 2500f;

    /// <summary>How far outside the Lattice's ring of primary anchors the target is placed, so a fight never crowds it.</summary>
    [DataField]
    public float LatticeClearance = 3500f;
}

/// <summary>Find a wreck and bring back an item from it.</summary>
public sealed partial class WGContractRecovery : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    [DataField(required: true)]
    public EntProtoId Item;

    /// <summary>How many of the item are placed aboard, rolled between the two; every one must be brought in.</summary>
    [DataField]
    public Vector2i Count = new(1, 1);

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 5000f;

    /// <summary>How far the target must be from every station, the contractor's included.</summary>
    [DataField]
    public float StationClearance = 2500f;

    /// <summary>Where the item goes. <see cref="WGContractEnd.Other"/> is not used here.</summary>
    [DataField]
    public WGContractEnd To = WGContractEnd.Contractor;

    /// <summary>Hostile mobs placed aboard the wreck.</summary>
    [DataField]
    public List<WGContractSpawn> Infestation = new();

    /// <summary>Pay added per unlocked node, for a xenoarchaeology artifact brought in analysed.</summary>
    [DataField]
    public int PerUnlockedNode;
}

/// <summary>Scan every anomaly aboard a derelict with an anomaly scanner before any of them collapses.</summary>
public sealed partial class WGContractSurvey : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    /// <summary>Anomalies to pick from, one roll per anomaly placed.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Anomalies = new();

    /// <summary>How many anomalies, rolled between the two.</summary>
    [DataField]
    public Vector2i Count = new(1, 1);

    /// <summary>Pay added per anomaly.</summary>
    [DataField]
    public int PerAnomaly;

    /// <summary>Hostile mobs placed aboard the derelict.</summary>
    [DataField]
    public List<WGContractSpawn> Infestation = new();

    [DataField]
    public float MinDistance = 3000f;

    [DataField]
    public float MaxDistance = 5000f;

    /// <summary>How far the derelict must be from every station, the contractor's included.</summary>
    [DataField]
    public float StationClearance = 2500f;

    /// <summary>Derelicts loaded side by side, the anomalies spread across them.</summary>
    [DataField]
    public int Derelicts = 1;
}

/// <summary>Tow a derelict to within range of the contractor's station; it fails if the hull is destroyed.</summary>
public sealed partial class WGContractTow : WGContractObjective
{
    [DataField(required: true)]
    public List<ResPath> Wrecks = new();

    /// <summary>Metres between the derelict's hull and the station's that count as delivered.</summary>
    [DataField]
    public float Range = 150f;

    /// <summary>Hostile mobs placed aboard the derelict.</summary>
    [DataField]
    public List<WGContractSpawn> Infestation = new();

    [DataField]
    public float MinDistance = 2500f;

    [DataField]
    public float MaxDistance = 4000f;

    /// <summary>How far the derelict must be from every station, the contractor's included.</summary>
    [DataField]
    public float StationClearance = 2000f;
}

/// <summary>Entities placed on random free tiles of a contract's wreck.</summary>
[DataDefinition, Serializable]
public sealed partial class WGContractSpawn
{
    [DataField(required: true)]
    public EntProtoId Entity;

    /// <summary>How many, rolled between the two.</summary>
    [DataField]
    public Vector2i Count = new(1, 1);
}

/// <summary>Escort an encounter ship to another station; done when it has flown its route.</summary>
public sealed partial class WGContractEscort : WGContractObjective
{
    /// <summary>Encounters to start, one picked per offer. Each needs a ship that flies the route.</summary>
    [DataField(required: true)]
    public List<ProtoId<WGEncounterPrototype>> Encounters = new();

    /// <summary>Key of the ship to protect.</summary>
    [DataField]
    public string Ship = "freighter";

    /// <summary>Contractors whose stations it may be bound for; empty for any.</summary>
    [DataField]
    public List<ProtoId<WGContractorPrototype>> Destinations = new();

    /// <summary>How far out from the contractor's station it starts.</summary>
    [DataField]
    public float MinDistance = 1200f;

    [DataField]
    public float MaxDistance = 2000f;

    /// <summary>Pay added per kilometre of the run.</summary>
    [DataField]
    public int PerKilometre;
}

/// <summary>Companies on one side: they may help each other's contracts.</summary>
[Prototype("wgContractFaction")]
public sealed partial class WGContractFactionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<CompanyPrototype>> Companies = new();
}
