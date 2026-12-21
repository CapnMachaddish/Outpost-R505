using Content.Shared.Dataset;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.NpcCrew;

/// <summary>
/// What kind of people crew a ship: the bodies they come in, what each role wears and carries, how skilled they
/// are and who among them fights. Every crewman rolls his own body and loadout from the pools.
/// </summary>
[Prototype("wgCrewProfile")]
public sealed partial class WGCrewProfilePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Crew body prototypes, one picked per crewman. List one more often to make it more common.</summary>
    [DataField]
    public List<EntProtoId> Bodies = new();

    /// <summary>Skill levels, one picked for the whole crew.</summary>
    [DataField]
    public List<WGCrewSkill> Skills = new();

    /// <summary>Loadouts by role, one picked per crewman of that role.</summary>
    [DataField]
    public Dictionary<ProtoId<WGCrewRolePrototype>, List<ProtoId<StartingGearPrototype>>> Loadouts = new();

    /// <summary>
    /// The pressure kit a crewman puts on when his air goes bad or his post has none: the faction's suit with its own
    /// helmet, a mask and a tank. Left out, he fetches what his ship stores instead.
    /// </summary>
    [DataField]
    public ProtoId<StartingGearPrototype>? VoidKit;

    /// <summary>The belt, bag, jetpack and air tank each crewman starts with on a ship. Left out, the default kit.</summary>
    [DataField]
    public ProtoId<WGCrewShipKitPrototype>? ShipKit;

    /// <summary>Pressure kits by loadout, in place of <see cref="VoidKit"/>: a guard's hardsuit over a hand's EVA suit.</summary>
    [DataField]
    public Dictionary<ProtoId<StartingGearPrototype>, ProtoId<StartingGearPrototype>> VoidKits = new();

    /// <summary>Skill tiers a crewman with this loadout stands above (or, negative, below) the crew's skill.</summary>
    [DataField]
    public Dictionary<ProtoId<StartingGearPrototype>, int> SkillOffsets = new();

    /// <summary>Roles that fight differently from their role's default.</summary>
    [DataField]
    public Dictionary<ProtoId<WGCrewRolePrototype>, WGCrewEngagement> Engagement = new();

    /// <summary>Chance, from 0 to 1 by role, that a crewman is a coward: he never fights and takes shelter instead.</summary>
    [DataField]
    public Dictionary<ProtoId<WGCrewRolePrototype>, float> Cowards = new();

    /// <summary>Datasets every crewman's first and last name are drawn from. Left out, each keeps the name his body rolled.</summary>
    [DataField]
    public ProtoId<DatasetPrototype>? FirstNames;

    [DataField]
    public ProtoId<DatasetPrototype>? LastNames;

    /// <summary>Components every crewman gets, such as an accent.</summary>
    [DataField]
    public ComponentRegistry Components = new();

    /// <summary>
    /// Numob traits (<c>mobTrait</c>) every crewman gets on top of the Crew family's and his skill's: how this
    /// faction's people fight on foot and the doctrine its ships fight by. Server prototypes, so named as text.
    /// </summary>
    [DataField]
    public List<string> Traits = new();

    /// <summary>Whether its ships never count one another as attackers, however much fire passes between them: a machine fleet does not turn on itself.</summary>
    [DataField]
    public bool ForgivesOwn;

    /// <summary>
    /// Stray ship weapon hits in 30 s its ships let pass from any vessel not crewed by NPCs, whatever its colours, in
    /// place of the few they allow their own faction: a station's guard takes a lot of fire before it turns.
    /// </summary>
    [DataField]
    public int? StrayHits;

    /// <summary>Whether its ships hold fire on any ship with a living player aboard, or docked to one, even under fire: a station's guard doesn't wreck people's ships to hit whoever is alongside them.</summary>
    [DataField]
    public bool SparesCrewedShips;

    /// <summary>Titles its crews carry in place of a role's own, by role: an automaton is a Helm Unit, not a First Officer.</summary>
    [DataField]
    public Dictionary<ProtoId<WGCrewRolePrototype>, LocId> Titles = new();

    /// <summary>Hull parts swapped out when a ship is crewed with this profile: a pirate hull loses its durasteel for plastitanium.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> HullSwaps = new();
}
