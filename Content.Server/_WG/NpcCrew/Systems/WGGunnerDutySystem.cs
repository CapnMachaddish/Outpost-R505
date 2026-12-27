using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._Mono.NPC.HTN;
using Content.Server._WG.BoardingAction;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Cockpit;
using Content.Server._WG.NpcCrew.HTN;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Performance;
using Content.Shared.Interaction;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Runs ship targeting only while a living gunner operates an available console.</summary>
public sealed partial class WGGunnerDutySystem : EntitySystem, IWGCrewConsoleDuty
{
    string IWGCrewConsoleDuty.Duty => WGCrewDuties.Gunnery;
    string IWGCrewConsoleDuty.ConsoleKey => ConsoleKey;
    string IWGCrewConsoleDuty.CoordinatesKey => CoordinatesKey;
    bool IWGCrewConsoleDuty.TryFindConsole(EntityUid mob, bool any, out EntityUid console) => TryFindConsole(mob, out console);
    bool IWGCrewConsoleDuty.TakeConsole(EntityUid mob, EntityUid console) => TryTakeConsole(mob, console);
    bool IWGCrewConsoleDuty.AtConsole(EntityUid mob) => TryComp<WGGunnerDutyComponent>(mob, out var duty) && duty.AtConsole;
    bool IWGCrewConsoleDuty.KeepsOnFailure(EntityUid mob) => true;
    void IWGCrewConsoleDuty.ReleaseConsole(EntityUid mob) => Release(mob);

    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private WGHackHarpoonSystem _hack = default!;
    [Dependency] private WGCrewSparedSystem _spared = default!;
    [Dependency] private Robust.Shared.Random.IRobustRandom _skillRandom = default!;
    [Dependency] private WGCrewObjectiveSystem _objectives = default!;
    [Dependency] private WGCrewSecuritySystem _security = default!;
    [Dependency] private WGCrewEscortSystem _escorts = default!;
    [Dependency] private WGCrewShipStatusSystem _status = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private ShipTargetingSystem _targeting = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private NPCCombatSystem _npcCombat = default!;
    [Dependency] private Content.Server._WG.Numob.NumobSystem _numob = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Robust.Shared.Physics.Systems.SharedPhysicsSystem _physics = default!;

    public const string ConsoleKey = "WGCrewGunneryConsole";
    public const string CoordinatesKey = "WGCrewGunneryCoordinates";

    private static readonly TimeSpan SelectionInterval = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan ReachInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConsoleReachInterval = TimeSpan.FromSeconds(2);

    /// <summary>A target a little past the measured reach still counts, so one on the edge isn't dropped and picked up again.</summary>
    private const float ReachSlack = 1.1f;

    private readonly Dictionary<EntityUid, EntityUid> _occupants = new();
    private readonly Dictionary<EntityUid, (TimeSpan Next, EntityUid? Target)> _selections = new();
    private readonly HashSet<EntityUid> _driven = new();

    /// <summary>How often a gunner shares its guns out among its targets.</summary>
    private static readonly TimeSpan BatteryInterval = TimeSpan.FromSeconds(1);

    /// <summary>The most ships one gunner fires on at once, and the guns it wants on each before it takes on another.</summary>
    private const int MaxTargets = 4;
    private const int GunsPerTarget = 2;

    /// <summary>Per gunner: its guns, shared out among the ships it fires on. The first is the one it chose.</summary>
    private readonly Dictionary<EntityUid, (TimeSpan Next, List<(EntityUid Target, List<EntityUid> Guns)> Groups)> _batteries = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(ShipTargetingSystem));
        SubscribeLocalEvent<WGGunnerDutyComponent, ComponentShutdown>(OnDutyShutdown);
        SubscribeLocalEvent<FireControllableComponent, AnchorStateChangedEvent>(OnGunAnchored);
    }

    /// <summary>A gunner that is deleted mid-duty leaves no selection or console claim behind.</summary>
    private void OnDutyShutdown(Entity<WGGunnerDutyComponent> ent, ref ComponentShutdown args)
    {
        _batteries.Remove(ent);
        _selections.Remove(ent.Owner);
        if (ent.Comp.Console is { } console && _occupants.TryGetValue(console, out var holder) && holder == ent.Owner)
            _occupants.Remove(console);
    }

    /// <summary>Chooses the nearest powered, unoccupied gunnery console on the crewman's grid.</summary>
    public bool TryFindConsole(EntityUid mob, out EntityUid console)
    {
        console = default;
        if (Transform(mob).GridUid is not { } grid || !_crew.MayCrewGrid(mob, grid))
            return false;
        var best = float.MaxValue;
        var query = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var transform))
        {
            if (!Usable(uid, grid, mob))
                continue;
            var distance = (_transform.GetWorldPosition(transform) - _transform.GetWorldPosition(mob)).LengthSquared();
            if (distance >= best)
                continue;
            best = distance;
            console = uid;
        }
        return best < float.MaxValue;
    }

    private bool Usable(EntityUid console, EntityUid grid, EntityUid mob)
    {
        if (TerminatingOrDeleted(console) || !HasComp<FireControlConsoleComponent>(console)
            || Transform(console).GridUid != grid || !Transform(console).Anchored || !_power.IsPowered(console))
            return false;
        // Only an authorized operator at the screen takes the console from the gunner.
        foreach (var actor in _ui.GetActors(console, FireControlConsoleUiKey.Key)
                     .Concat(EntityManager.System<WGCockpitGunnerySystem>().GetActors(console)))
        {
            if (actor != mob && (_crew.SameCrew(mob, actor) || _security.IsAuthorized(mob, actor)))
                return false;
        }
        if (!_occupants.TryGetValue(console, out var other) || other == mob)
            return true;
        if (!TerminatingOrDeleted(other) && TryComp<WGGunnerDutyComponent>(other, out var duty)
            && duty.AtConsole && duty.Console == console)
            return false;
        _occupants.Remove(console);
        return true;
    }

    /// <summary>Takes a console after walking within normal interaction range.</summary>
    public bool TryTakeConsole(EntityUid mob, EntityUid console)
    {
        if (!TryComp<WGGunnerDutyComponent>(mob, out var duty) || Transform(mob).GridUid is not { } grid
            || HasComp<ActorComponent>(mob))
            return false;

        var refused = !_npcCombat.CanNpcShoot(mob) ? "cannot-attack"
            : !Usable(console, grid, mob) ? "unusable"
            : !_interaction.InRangeUnobstructed(mob, console) ? "out-of-reach"
            : null;
        if (refused != null)
        {
            _numob.TraceNote(mob, "console-refused", $"{GetNetEntity(console).Id} {refused}");
            return false;
        }
        if (duty.AtConsole && duty.Console is { } previous && previous != console
            && _occupants.TryGetValue(previous, out var holder) && holder == mob)
            _occupants.Remove(previous);
        duty.Console = console;
        duty.AtConsole = true;
        _occupants[console] = mob;
        EntityManager.System<WGCrewRoutineSystem>().Face(mob, console);
        return true;
    }

    /// <summary>Stops all targeting owned by this gunner and releases the console.</summary>
    public void Release(EntityUid mob)
    {
        _targeting.Stop(mob);
        _selections.Remove(mob);
        if (!TryComp<WGGunnerDutyComponent>(mob, out var duty))
            return;
        duty.AtConsole = false;
        if (duty.Console is { } console && _occupants.TryGetValue(console, out var holder) && holder == mob)
            _occupants.Remove(console);
    }

    /// <summary>
    /// Drops the kept target choice of a crew's gunners, so a changed security policy is acted on next tick rather
    /// than when their quarter-second selection comes round.
    /// </summary>
    public void Reselect(EntityUid grid, string group)
    {
        foreach (var uid in _selections.Keys.ToArray())
        {
            if (TryComp<WGCrewComponent>(uid, out var crew) && crew.Group == group && Transform(uid).GridUid == grid)
                _selections.Remove(uid);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        _driven.Clear();
        _defended.Clear();
        _onMissiles.Clear();
        WatchMissiles(now);
        var query = EntityQueryEnumerator<WGGunnerDutyComponent, WGCrewComponent, HTNComponent>();
        while (query.MoveNext(out var uid, out var duty, out var crew, out var htn))
        {
            if (!duty.AtConsole)
            {
                _targeting.Stop(uid);
                _selections.Remove(uid);
                _batteries.Remove(uid);
                continue;
            }
            if (crew.Duty != WGCrewDuties.Gunnery || !htn.Enabled || HasComp<ActorComponent>(uid)
                || duty.Console is not { } console || Transform(uid).GridUid is not { } grid
                || TerminatingOrDeleted(console)
                || now >= duty.NextPostCheck && !HoldsPost(uid, duty, htn, console, grid, now))
            {
                Release(uid);
                continue;
            }
            if (now >= duty.NextReach)
            {
                duty.NextReach = now + ReachInterval;
                duty.Reach = GunReach(grid);
            }
            // The guns are aimed on the targeting system's turns, so their lines are only needed then.
            var aimTurn = WGTickSpread.Due(uid, _timing.CurTick, ShipTargetingSystem.WGAimPeriod);
            RollAim(duty, crew, now);
            if (_defended.Add(grid))
                Defend(uid, grid, crew, duty, aimTurn, now);

            // Target selection runs four times a second; the chosen ship is kept in between while it exists.
            var here = _transform.GetMapCoordinates(grid);
            if (!_selections.TryGetValue(uid, out var selection) || now >= selection.Next
                || selection.Target is { } kept && TerminatingOrDeleted(kept))
            {
                selection = (now + SelectionInterval, SelectTarget(uid, grid, crew, duty, here));
                _selections[uid] = selection;
            }
            if (selection.Target is { } hostile && _driven.Add(grid))
            {
                var skill = WGCrewSkills.Of(crew);
                // A ship with guns to spare fires on several attackers at once, each gun on the one nearest it.
                if (!_batteries.TryGetValue(uid, out var battery) || now >= battery.Next || battery.Groups.Count == 0
                    || battery.Groups[0].Target != hostile)
                {
                    battery = (now + BatteryInterval, Allot(uid, grid, crew, duty, here, hostile));
                    _batteries[uid] = battery;
                }

                var laid = new EntityCoordinates(hostile, Lay(grid, hostile, duty));
                if (_targeting.Target(uid, laid) is { } aim)
                {
                    aim.LeadingAccuracy = skill.Leading;
                    aim.OffgridLeadingAccuracy = skill.Leading;
                    // The guns are this gunner's to share out: the targeting system is kept from taking them all back.
                    // A gun with a bystander in its line holds its fire.
                    var cannons = aim.Cannons;
                    if (aimTurn)
                    {
                        cannons.Clear();
                        if (battery.Groups.Count > 0)
                            cannons.AddRange(ClearGuns(grid, crew.Group, battery.Groups[0].Guns.Where(gun => !_onMissiles.Contains(gun)), hostile, _transform.ToMapCoordinates(laid)));
                    }
                    aim.WeaponCheckAccum = 3600f;
                }

                if (aimTurn && battery.Groups.Count > 1 && TryComp<PhysicsComponent>(grid, out var body))
                {
                    for (var i = 1; i < battery.Groups.Count; i++)
                    {
                        var (other, guns) = battery.Groups[i];
                        if (Engageable(uid, grid, crew, duty, here, other, true) == null)
                            continue;

                        var at = _transform.ToMapCoordinates(new EntityCoordinates(other, Lay(grid, other, duty)));
                        var clear = ClearGuns(grid, crew.Group, guns.Where(gun => !_onMissiles.Contains(gun)), other, at);
                        if (clear.Count > 0)
                            _targeting.FireWeapons(grid, clear, at, body.LinearVelocity, _physics.GetMapLinearVelocity(other) * skill.Leading, uid);
                    }
                }
            }
            else
            {
                _targeting.Stop(uid);
                _batteries.Remove(uid);
            }
        }
    }

    /// <summary>A less skilled gunner lays the guns off the target; how far is drawn afresh every few seconds.</summary>
    private void RollAim(WGGunnerDutyComponent duty, WGCrewComponent crew, TimeSpan now)
    {
        if (now < duty.NextAimError)
            return;

        var error = WGCrewSkills.Of(crew).GunneryError;
        duty.NextAimError = now + TimeSpan.FromSeconds(3);
        duty.AimError = error > 0f ? _skillRandom.NextAngle().ToVec() * _skillRandom.NextFloat(error) : Vector2.Zero;
    }

    /// <summary>The costlier checks that a gunner still holds its post, run at the selection pace.</summary>
    private bool HoldsPost(EntityUid uid, WGGunnerDutyComponent duty, HTNComponent htn, EntityUid console, EntityUid grid, TimeSpan now)
    {
        duty.NextPostCheck = now + SelectionInterval;
        return _npcCombat.CanNpcShoot(uid) && Usable(console, grid, uid) && ReachesConsole(uid, duty, console, now)
               && (htn.Plan is not { } plan || plan.Tasks.Any(task => task.Operator is WGTakeConsoleOperator { Console: WGCrewConsole.Gunnery }));
    }

    /// <summary>
    /// Whether the gunner still reaches its console. While neither has moved the ray between them is cast once in
    /// <see cref="ConsoleReachInterval"/>, not at every post check.
    /// </summary>
    private bool ReachesConsole(EntityUid uid, WGGunnerDutyComponent duty, EntityUid console, TimeSpan now)
    {
        var stands = (console, Transform(uid).LocalPosition, Transform(console).LocalPosition);
        if (now < duty.NextReachCheck && duty.ReachedFrom == stands)
            return true;

        if (!_interaction.InRangeUnobstructed(uid, console))
            return false;

        duty.NextReachCheck = now + ConsoleReachInterval;
        duty.ReachedFrom = stands;
        return true;
    }

    /// <summary>Where the guns are laid on a ship, in its own frame: off it by the gunner's error, and well clear for a warning shot.</summary>
    internal Vector2 Lay(EntityUid grid, EntityUid target, WGGunnerDutyComponent duty)
    {
        if (!_alerts.IsWarningShot(grid, target))
            return duty.AimError + (duty.Focus == target && duty.AimPoint is { } part ? part : Vector2.Zero);

        var hull = CompOrNull<MapGridComponent>(target)?.LocalAABB ?? default;
        var from = Vector2.Transform(_transform.GetWorldPosition(grid), _transform.GetInvWorldMatrix(target));
        return duty.AimError + WarningShotAim(from, hull);
    }

    /// <summary>
    /// Where a warning shot is laid, in its target's frame: abeam of the line of fire by the hull's radius and a margin,
    /// so the shot passes the hull whichever way it points.
    /// </summary>
    public static Vector2 WarningShotAim(Vector2 from, Box2 hull)
    {
        var line = hull.Center - from;
        var side = line.LengthSquared() > 1f ? Vector2.Normalize(new Vector2(-line.Y, line.X)) : Vector2.UnitX;
        return hull.Center + side * (hull.Size.Length() / 2f + WarningShotMargin);
    }

    /// <summary>
    /// Shares a ship's guns out among the ships it may fire on: the gunner's chosen target first, then the nearest
    /// others, one more for every <see cref="GunsPerTarget"/> guns up to <see cref="MaxTargets"/>. Each gun takes
    /// the target nearest it, so a ship beset from both sides answers both. A ship with few guns keeps them together.
    /// </summary>
    private List<(EntityUid Target, List<EntityUid> Guns)> Allot(EntityUid uid, EntityUid grid, WGCrewComponent crew,
        WGGunnerDutyComponent duty, MapCoordinates here, EntityUid primary)
    {
        var guns = new List<(EntityUid Gun, Vector2 At)>();
        foreach (var gun in Mounted(grid))
        {
            guns.Add((gun, _transform.GetWorldPosition(gun)));
        }

        var targets = new List<(EntityUid Target, Vector2 At)> { (primary, _transform.GetWorldPosition(primary)) };
        var wanted = Math.Clamp(guns.Count / GunsPerTarget, 1, MaxTargets);
        if (wanted > 1)
        {
            var others = new List<(EntityUid Target, float Distance)>();
            foreach (var ship in _alerts.GetHostileShips(grid, crew.Group))
            {
                if (ship != primary && Engageable(uid, grid, crew, duty, here, ship, true) is { } distance)
                    others.Add((ship, distance));
            }

            others.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var (ship, _) in others)
            {
                if (targets.Count >= wanted)
                    break;
                targets.Add((ship, _transform.GetWorldPosition(ship)));
            }
        }

        var groups = new List<(EntityUid Target, List<EntityUid> Guns)>();
        foreach (var (target, _) in targets)
        {
            groups.Add((target, new List<EntityUid>()));
        }

        foreach (var (gun, at) in guns)
        {
            var nearest = 0;
            var best = float.MaxValue;
            for (var i = 0; i < targets.Count; i++)
            {
                var distance = (targets[i].At - at).LengthSquared();
                if (distance >= best)
                    continue;
                best = distance;
                nearest = i;
            }

            groups[nearest].Guns.Add(gun);
        }

        // The chosen target is never left without a gun: it takes one from the best armed of the others.
        if (groups[0].Guns.Count == 0 && guns.Count > 0)
        {
            var donor = 1;
            for (var i = 2; i < groups.Count; i++)
            {
                if (groups[i].Guns.Count > groups[donor].Guns.Count)
                    donor = i;
            }

            var spare = groups[donor].Guns;
            groups[0].Guns.Add(spare[^1]);
            spare.RemoveAt(spare.Count - 1);
        }

        groups.RemoveAll(group => group.Target != primary && group.Guns.Count == 0);
        return groups;
    }

    /// <summary>The ships a gunner is firing on right now, its chosen target first, with the guns on each.</summary>
    public IReadOnlyList<(EntityUid Target, List<EntityUid> Guns)> Batteries(EntityUid gunner)
    {
        return _batteries.TryGetValue(gunner, out var battery) ? battery.Groups : Array.Empty<(EntityUid, List<EntityUid>)>();
    }

    /// <summary>
    /// The nearest live threat in reach: an assigned target, or a ship that attacked, a hostile docker or a hostile
    /// faction. Ships that fired on this one come before intruders a patrol zone merely reported, and the pack's
    /// target before any other but a nearer ship firing on this one.
    /// </summary>
    private EntityUid? SelectTarget(EntityUid uid, EntityUid grid, WGCrewComponent crew, WGGunnerDutyComponent duty,
        MapCoordinates here)
    {
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        var bestZone = false;
        EntityUid? focus = null;
        var focusDistance = float.MaxValue;
        if (_objectives.AttackTarget(grid, crew.Group) is { } assigned
            && Engageable(uid, grid, crew, duty, here, assigned, _alerts.IsHostileShip(grid, crew.Group, assigned)) is { } first)
        {
            // The pack's ship is often the one the crew was sent at, which is no hostile until it fires back.
            if (assigned == duty.Focus)
                (focus, focusDistance) = (assigned, first);
            best = assigned;
            bestDistance = first;
        }

        // A ship shooting at this one from nearer than the pack's target is answered; the rest of the pack stays on it.
        EntityUid? shooter = null;
        var shooterDistance = float.MaxValue;
        foreach (var ship in _alerts.GetHostileShips(grid, crew.Group))
        {
            if (Engageable(uid, grid, crew, duty, here, ship, true) is not { } distance)
                continue;
            if (ship == duty.Focus)
            {
                (focus, focusDistance) = (ship, distance);
                continue;
            }

            if (_alerts.FiredShipGuns(grid, crew.Group, ship) && distance < shooterDistance)
                (shooter, shooterDistance) = (ship, distance);
            var zone = _alerts.IsZoneThreat(grid, crew.Group, ship);
            var better = best == null || (!zone && bestZone) || (zone == bestZone && distance < bestDistance);
            if (!better)
                continue;
            best = ship;
            bestDistance = distance;
            bestZone = zone;
        }

        if (focus != null)
            return shooter != null && shooterDistance < focusDistance ? shooter : focus;
        return best;
    }

    /// <summary>How far clear of a vessel's hull a warning shot is laid.</summary>
    private const float WarningShotMargin = 60f;

    /// <summary>Whether a ship's standing policy keeps its gunners from opening fire on a ship that hasn't fired first.</summary>
    public bool HoldsFireByPolicy(EntityUid grid)
    {
        return CompOrNull<WGGunnerPolicyComponent>(grid)?.Policy is WGGunnerPolicy.DefendDocked or WGGunnerPolicy.WhenFiredOn;
    }

    /// <summary>Squared distance to a ship this gunner may fire on, or null when it must hold fire.</summary>
    private float? Engageable(EntityUid uid, EntityUid grid, WGCrewComponent crew, WGGunnerDutyComponent duty,
        MapCoordinates here, EntityUid ship, bool hostile)
    {
        if (ship == grid || TerminatingOrDeleted(ship))
            return null;
        // A cloaked ship is not seen, even one the crew was sent after.
        if (EntityManager.System<WGCrewStealthSystem>().ShipUnseen(ship))
            return null;
        // A hacking dart's lockdown keeps the guns off the ship it came from.
        if (_hack.IsLockedOut(grid, ship))
            return null;
        if (_spared.HoldsFireOn(grid, ship))
            return null;
        // A player vessel of the crew's faction is fired on only once its own fire has made it an attacker.
        if (_spared.Spared(grid, ship) && !_alerts.FiredShipGuns(grid, crew.Group, ship))
            return null;
        // A boarding party's ship only answers ship guns with its own.
        if (HasComp<WGHoldFireComponent>(grid) && !_alerts.FiredShipGuns(grid, crew.Group, ship))
            return null;
        // An assigned target starts out of range, so only its state releases the gunner, as for the pilot.
        var assigned = _objectives.IsAttackTarget(grid, crew.Group, ship);
        // A ship that has fired on this one is answered from beyond a deterring crew's range, as its captain does.
        var fired = !assigned && _alerts.FiredShipGuns(grid, crew.Group, ship);
        if (!assigned && !fired && HoldsFireByPolicy(grid))
            return null;
        if (_status.ShouldDisengage(grid, ship, range: !assigned && !fired, shooter: fired))
            return null;
        // Reported attackers stay targets even inside the formation for their attack window.
        if (!hostile && (_escorts.AreInFormation(grid, ship)
                || _factions.IsEntityFriendly(uid, ship) && !assigned
                    && !_security.IsHostileDockingTarget(grid, crew.Group, ship)))
            return null;
        var there = _transform.GetMapCoordinates(ship);
        if (there.MapId != here.MapId)
            return null;
        var distance = (there.Position - here.Position).LengthSquared();
        // Rounds that cannot reach the aim point are skipped by the targeting system, so don't hold a target past them.
        var limit = MathF.Min(duty.Range, duty.Reach * ReachSlack);
        return distance <= limit * limit ? distance : (float?) null;
    }

    /// <summary>The farthest any armed gun of the grid can hit, from its ammunition; unlimited when none can be measured.</summary>
    private float GunReach(EntityUid grid)
    {
        var reach = 0f;
        // Its callers keep the answer for ReachInterval, so it can't come from a list a gun is missing from.
        foreach (var uid in Mounted(grid, fresh: true))
        {
            if (!TryComp<GunComponent>(uid, out var gun) || !_guns.TryNextShootPrototype((uid, gun), out var proto))
                continue;

            reach = MathF.Max(reach, RoundReach(gun, proto, out _));
        }

        return reach > 0f ? reach : float.MaxValue;
    }
}
