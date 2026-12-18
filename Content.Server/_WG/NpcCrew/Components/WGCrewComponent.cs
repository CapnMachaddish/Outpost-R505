using Content.Shared._WG.NpcCrew;
using Content.Server._WG.ShipAccess;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Components;

/// <summary>
/// An NPC crewman: works its duty at its post and fights by its engagement rule, numob's
/// <c>MobRulesComponent.Engagement</c>. Mirrored to the HTN blackboard by <c>WGCrewSystem</c>.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrewComponent : Component
{
    /// <summary>Mission flight limits retained even when the crew has no living pilot.</summary>
    [DataField]
    public WGCrewNavigationSettings Navigation = new();

    /// <summary>When the crewman may next say a contact line on the crew intercom.</summary>
    public TimeSpan NextReport;
    public TimeSpan NextPatrol;

    /// <summary>The guard round point last offered to its patrol, which only that point's pick acts on.</summary>
    [ViewVariables]
    public EntityCoordinates? OfferedPatrol;

    /// <summary>How long a guard waits to try again when the patrol post it picked is held by a mate.</summary>
    [DataField]
    public TimeSpan PatrolRetryGap = TimeSpan.FromSeconds(10);

    /// <summary>Hostiles a report on the crew radio told it of, and until when it knows of them that way.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> RadioSightings = new();

    /// <summary>
    /// When each attacker last struck this crewman itself, kept a short while for kill credit, campaigns and a
    /// bartender's grudge. Its AI reads attackers from numob's memory (<c>MobSensesComponent</c>), never from here.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Struck = new();

    /// <summary>Whether this crew puts its troubles on the air. Raiders don't.</summary>
    [DataField]
    public bool CallsForHelp = true;

    [DataField]
    public ProtoId<WGCrewRolePrototype>? Role;

    /// <summary>The crew profile the crewman was spawned with, for the titles it gives its roles.</summary>
    [DataField]
    public ProtoId<WGCrewProfilePrototype>? Profile;

    /// <summary>The pressure kit its profile gives its loadout, put on when its air goes bad. Null to fetch one.</summary>
    [DataField]
    public ProtoId<StartingGearPrototype>? VoidKit;

    /// <summary>Duty branch of the crew HTN root worked when not fighting.</summary>
    [DataField]
    public string Duty = WGCrewDuties.Guard;

    /// <summary>Whether on-sight crew share targets with their group aboard this ship.</summary>
    [DataField]
    public bool ShareAlerts = true;

    /// <summary>Keep this crewman's AI running without nearby player bodies.</summary>
    [DataField]
    public bool KeepActive = true;

    /// <summary>Whether this crewman goes looking for hostiles it cannot see. Off, it fights only what is in sight.</summary>
    [DataField]
    public bool Pursues = true;

    /// <summary>Everyone aboard with the same group is one crew.</summary>
    [DataField]
    public string Group = string.Empty;

    /// <summary>Ships whose crews share a battlegroup are allies and answer each other's threats.</summary>
    [DataField]
    public string Battlegroup = string.Empty;

    /// <summary>How well this crewman's crew shoots, lays ship guns and flies; the same for everyone aboard.</summary>
    [DataField]
    public WGCrewSkill Skill = WGCrewSkill.Veteran;

    /// <summary>Tiers this crewman stands above or below <see cref="Skill"/>, from its profile's loadout. See <see cref="WGCrewSkills.Effective"/>.</summary>
    [DataField]
    public int SkillOffset;

    /// <summary>The crewman's gun refills itself when it runs dry, so it never falls back to its fists.</summary>
    [DataField]
    public bool InfiniteAmmo;

    /// <summary>When this crew stops attacking another ship.</summary>
    [DataField]
    public WGCrewDisengage Disengage = WGCrewDisengage.Disable;

    /// <summary>Deter: the distance beyond which an attacker is left alone.</summary>
    [DataField]
    public float DisengageRange = 500f;

    /// <summary>
    /// Where the duty is worked and where the crewman returns to, its numob leash home
    /// (<c>WGCrewSystem.SyncHome</c>). Grid-relative.
    /// </summary>
    [DataField]
    public EntityCoordinates? Post;

    /// <summary>
    /// The ship the crewman spawned on, kept whatever its post becomes later (a boarding, a recall). Set once, at
    /// spawn or with its first post (<c>WGCrewSystem.HomeShip</c>).
    /// </summary>
    [DataField]
    public EntityUid? HomeShip;

    /// <summary>Where on <see cref="HomeShip"/> it was first placed, the spot it flies back to when adrift.</summary>
    [DataField]
    public EntityCoordinates? HomeSpot;

    /// <summary>
    /// Share of its health lost past which a pilot or gunner leaves a console under fire from another ship. Below it
    /// it stays at it.
    /// </summary>
    [DataField]
    public float RelieveAt = 0.5f;

    /// <summary>How long a fit pilot who has not yet reached the shuttle console may be on its way before a crewmate takes it.</summary>
    [DataField]
    public TimeSpan HelmAwayLimit = TimeSpan.FromSeconds(10);

    /// <summary>How long a pilot who sat at the shuttle console may be off it before a crewmate takes it over.</summary>
    [DataField]
    public TimeSpan HelmLeftLimit = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long the task board keeps it for a breach or a fire, or holds it back from bodies for one, before it
    /// decides that work is not reaching it (<c>WGCrewTaskBoardSystem</c>).
    /// </summary>
    [DataField]
    public TimeSpan TaskKeepTime = TimeSpan.FromSeconds(15);

    /// <summary>How long work that never reached it is left out of its choices.</summary>
    [DataField]
    public TimeSpan TaskSkipTime = TimeSpan.FromSeconds(30);

    /// <summary>How close to the post counts as being at it.</summary>
    [DataField]
    public float PostRange = 1.5f;

    /// <summary>
    /// How far from the post a crewman who has reached it must stray before it walks back: wider than
    /// <see cref="PostRange"/>, so a nudge from a crewmate doesn't send it back and forth.
    /// </summary>
    [DataField]
    public float PostLeaveRange = 2.5f;

    /// <summary>
    /// Whether it has reached its current post since it was set: until then <see cref="PostRange"/> decides when it
    /// walks to it, afterwards <see cref="PostLeaveRange"/>.
    /// </summary>
    [ViewVariables]
    public bool PostReached;

    /// <summary>The ship whose allow list holds this crewman's card, so deleting it revokes it.</summary>
    [ViewVariables]
    public EntityUid? AccessShip;

    /// <summary>The card key enrolled on <see cref="AccessShip"/>, kept so it is revoked even once the card is taken.</summary>
    [ViewVariables]
    public WGShipAccessKey? AccessKey;

    /// <summary><see cref="AccessKey"/>'s entry and door lists while it is dead, put back if it is revived.</summary>
    [ViewVariables]
    public WGShipAccessHold? AccessHold;

    /// <summary>Whether the role title has been put in front of the name.</summary>
    [ViewVariables]
    public bool Titled;
}
