using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.Map;

namespace Content.Server._WG.NpcCrew.Components;

/// <summary>
/// A crewman that can fly the ship: the shuttle console it takes and the orders it flies once there. Worked by
/// <c>WGPilotDutySystem</c> when the crewman's duty is Pilot.
/// </summary>
[RegisterComponent]
public sealed partial class WGPilotDutyComponent : Component
{
    /// <summary>Independent flight limits supplied by a mission or scenario.</summary>
    [DataField]
    public WGCrewNavigationSettings Navigation = new();

    /// <summary>Orbit task whose live profile speed and minimum radius apply.</summary>
    public WGCrewObjectiveKind OrbitKind = WGCrewObjectiveKind.Loiter;
    public float RequestedLoiterRadius = 60f;
    public float? LoiterSpeedOverride;
    public float EscortSpacing = 100f;

    /// <summary>Attack: the orbit radius the ship's pack asks for, in place of the profile's minimum.</summary>
    public float? AttackRadius;

    /// <summary>Attack: the orbit speed the pack asks for, in m/s above the target's; null for the profile's.</summary>
    public float? AttackSpeed;

    /// <summary>Attack: whether the orbit is flown clockwise, so two rings of a pack turn against each other.</summary>
    public bool AttackClockwise;

    /// <summary>
    /// Attack: a station held in place of the orbit, as metres from the middle of the attacked hull in the world's
    /// frame, so it keeps its bearing however the target turns. Null circles as usual.
    /// </summary>
    public System.Numerics.Vector2? AttackStation;

    /// <summary>
    /// Attack: the side of the hull kept towards the target at any range, as <c>WGPilotDutySystem.SectorSide</c>
    /// gives it, in place of the best armed one: a ship showing its armour or an undamaged side. Null for the guns'.
    /// </summary>
    public Angle? AttackFacing;

    /// <summary>Attack: flies straight into the target at full speed with its best armed side to it, and brakes for nothing.</summary>
    public bool AttackRam;

    /// <summary>Whether the pilot is flying a ramming attack right now.</summary>
    public bool Ramming => AttackRam && Orders == WGPilotOrder.Loiter && OrbitKind == WGCrewObjectiveKind.Attack;

    /// <summary>The ship the pack fights together; the captain turns to it before the nearest threat.</summary>
    public EntityUid? FocusTarget;

    /// <summary>Flight order resumed after physically clearing the current docks.</summary>
    public WGPilotOrder? ResumeOrder;
    public List<EntityCoordinates> ResumeWaypoints = new();
    /// <summary>Target-relative formation slot retained until the escort order changes.</summary>
    public System.Numerics.Vector2? EscortOffset;
    public int EscortSlot;

    /// <summary>Fixed station captured when Hold is ordered, with hysteresis for drift correction.</summary>
    public EntityCoordinates? HoldPosition;
    public Angle HoldHeading;

    /// <summary>Hold: the speed a station moved by <c>WGPilotDutySystem.SetHoldStation</c> is flown to; null for the profile's correction speed.</summary>
    public float? HoldSpeed;

    /// <summary>Hold: a vessel the hull's best armed side is kept to, before the nearest threat.</summary>
    public EntityUid? HoldFace;

    /// <summary>A person is flying the ship, so this crewman leaves the controls alone until then; orders restart after it.</summary>
    public TimeSpan? YieldedUntil;

    /// <summary>Without a captain aboard, whether this pilot evades attacking ships on their own.</summary>
    [DataField]
    public bool ReactToAttacks = true;

    /// <summary>Evading means running: flies directly away from the nearest attacking ship instead of circling it.</summary>
    [DataField]
    public bool FleeAttackers;

    /// <summary>Hold: turns the hull in place to put its guns on attackers or zone intruders; never chases.</summary>
    [DataField]
    public bool FaceThreats;

    /// <summary>A heading the steerer holds whatever the bearing to its target; set while close to an escort slot.</summary>
    public Angle? HeadingOverride;
    public bool CorrectingHold;

    /// <summary>Assigned shuttle console. Null takes the nearest powered shuttle console on the crewman's grid.</summary>
    [DataField]
    public EntityUid? Console;

    [DataField]
    public WGPilotOrder Orders = WGPilotOrder.Hold;

    /// <summary>GoTo: the points flown in turn.</summary>
    [DataField]
    public List<EntityCoordinates> Waypoints = new();

    /// <summary>GoTo: the waypoint being flown to.</summary>
    [DataField]
    public int WaypointIndex;

    /// <summary>Loiter: the point circled.</summary>
    [DataField]
    public EntityCoordinates? LoiterCenter;

    [DataField]
    public float LoiterRadius = 60f;

    /// <summary>Orbit speed allowance above the circled grid's world speed, in m/s.</summary>
    [DataField]
    public float LoiterSpeed = 6f;

    /// <summary>Follow: the grid kept in range.</summary>
    [DataField]
    public EntityUid? FollowTarget;

    [DataField]
    public float FollowRange = 150f;

    /// <summary>Maximum cruise speed, in m/s, or 0 for the hull's own limit; formation flight also accounts for the leader's velocity.</summary>
    [DataField]
    public float CruiseSpeed { get => Navigation.CruiseSpeed; set => Navigation.CruiseSpeed = value; }

    /// <summary>GoTo: how close to a waypoint counts as reaching it.</summary>
    [DataField]
    public float ArrivalRange = 60f;

    /// <summary>Dock: the grid docked with.</summary>
    [DataField]
    public EntityUid? DockTarget;

    /// <summary>
    /// Dock: how far out from the target dock the approach ends and the creep starts. Undock: how far to back off.
    /// </summary>
    [DataField]
    public float DockStandoff { get => Navigation.DockStandoff; set => Navigation.DockStandoff = value; }

    /// <summary>Dock: maximum approach speed, in m/s.</summary>
    [DataField]
    public float DockApproachSpeed { get => Navigation.DockApproachSpeed; set => Navigation.DockApproachSpeed = value; }

    /// <summary>Dock: maximum final approach speed, in m/s.</summary>
    [DataField]
    public float DockCreepSpeed { get => Navigation.DockCreepSpeed; set => Navigation.DockCreepSpeed = value; }

    /// <summary>Dock: seconds of creeping without the docks lining up before the attempt is abandoned.</summary>
    [DataField]
    public float DockCreepTimeout { get => Navigation.DockCreepTimeout; set => Navigation.DockCreepTimeout = value; }

    /// <summary>Dock: hand-flown attempts before giving up. Zero goes straight to the FTL fallback, or holds.</summary>
    [DataField]
    public int DockMaxAttempts = 3;

    /// <summary>Dock: the phase being flown.</summary>
    [ViewVariables]
    public WGDockPhase DockPhase;

    /// <summary>Dock: attempts failed so far.</summary>
    [ViewVariables]
    public int DockAttempts;

    /// <summary>Dock: the target's ports an attempt has failed at, passed over while any other can be reached.</summary>
    [ViewVariables]
    public HashSet<EntityUid> FailedDocks = new();

    /// <summary>Dock: whether the last look found no port to dock at, all of them taken or their lanes blocked.</summary>
    [ViewVariables]
    public bool DockBlocked;

    /// <summary>Dock: seconds spent in the current phase.</summary>
    [ViewVariables]
    public float DockPhaseTime;

    /// <summary>Dock: seconds the current approach may take, its timeout plus the flight to the standoff.</summary>
    [ViewVariables]
    public float DockApproachBudget;

    /// <summary>Dock: the chosen dock pair and the poses flown to.</summary>
    [ViewVariables]
    public WGDockPlan? DockPlan;

    /// <summary>Dock: the grid the ship hit during the creep since the last update.</summary>
    [ViewVariables]
    public EntityUid? DockCollision;

    /// <summary>Whether the crewman holds the shuttle console and is steering.</summary>
    [ViewVariables]
    public bool AtHelm;

    /// <summary>Whether the last GoTo, Dock or Undock was flown to its end.</summary>
    [ViewVariables]
    public bool OrdersCompleted;

    /// <summary>Undock: seconds to wait for crew posted to this ship who are off it before leaving without them.</summary>
    [DataField]
    public float AbsentCrewWait = 60f;

    /// <summary>Undock: seconds waited so far for absent crew.</summary>
    [ViewVariables]
    public float AbsentCrewWaited;

    /// <summary>Undock: whether crew were off the ship at the last check, re-read once a second.</summary>
    public bool CrewAway;
    public TimeSpan NextAbsentCheck;

    /// <summary>Whether any of the ship's docks was docked at the last check.</summary>
    [ViewVariables]
    public bool Docked;
    public TimeSpan NextDockCheck;

    /// <summary>Whether the held shuttle console was in reach and unobstructed at the last check.</summary>
    public bool HelmInReach;
    public TimeSpan NextReachCheck;

    /// <summary>The map the crewman was on at the last update; a change re-issues map-bound orders.</summary>
    public MapId LastMap = MapId.Nullspace;

    /// <summary>Whether the grid the current order flies to is on another map, so the ship waits in place.</summary>
    [ViewVariables]
    public bool AwaitingTarget;

    /// <summary>The escorted grid's console taken as its forward, cached for <see cref="LeaderConsoleOf"/>.</summary>
    public EntityUid? LeaderConsole;
    public EntityUid? LeaderConsoleOf;
    public TimeSpan NextLeaderConsoleCheck;
}
