using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Stops autonomous crew damage to allies before armor, wounds and retaliation process the hit.</summary>
public sealed partial class WGCrewFriendlyFireSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private WGCrewSecuritySystem _security = default!;
    [Dependency] private WGCrewObjectiveSystem _objectives = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private WGCrewEscortSystem _escorts = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private WGCrewRallySystem _rally = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedProjectileSystem _projectiles = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WoundDamageRoutingSystem _wounds = default!;

    /// <summary>How long one crew command attributes the weapon's automatic burst.</summary>
    private static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DamageableComponent, BeforeDamageChangedEvent>(OnDamage,
            before: [typeof(WoundDamageRoutingSystem), typeof(InventorySystem), typeof(WGCrewSystem), typeof(WGRadioOperatorSystem),
                typeof(Content.Server._WG.Traders.TraderFleeSystem)]);
        SubscribeLocalEvent<DamageableComponent, DamageModifyEvent>(OnDamageModify);
        SubscribeLocalEvent<DamageableComponent, PreventCollideEvent>(OnCollision);
        SubscribeLocalEvent<WGCrewShipFireComponent, ShotAttemptedEvent>(OnShotAttempt);
        SubscribeLocalEvent<WGCrewShipFireComponent, AmmoShotEvent>(OnShot);
    }

    /// <summary>Only autonomous crew commands grant protection; a later manual command clears it.</summary>
    public void TrackWeapon(EntityUid weapon, EntityUid user)
    {
        if (!HasComp<WGCrewComponent>(user) || HasComp<ActorComponent>(user))
        {
            RemComp<WGCrewShipFireComponent>(weapon);
            return;
        }
        var firing = EnsureComp<WGCrewShipFireComponent>(weapon);
        firing.Crew = user;
        firing.Launched = false;
        firing.Until = _timing.CurTime + BurstWindow;
    }

    private void OnShotAttempt(Entity<WGCrewShipFireComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.User != ent.Owner || !Commands(ent.Comp, ent.Owner))
            RemComp<WGCrewShipFireComponent>(ent);
    }

    /// <summary>A weapon stays attributed only to a living gunner of its grid, at its console, during its own burst.</summary>
    private bool Commands(WGCrewShipFireComponent firing, EntityUid weapon)
    {
        var gunner = firing.Crew;
        return _timing.CurTime <= firing.Until && !TerminatingOrDeleted(gunner) && !HasComp<ActorComponent>(gunner)
            && _mobs.IsAlive(gunner) && TryComp<WGCrewComponent>(gunner, out var crew)
            && _crew.HomeGrid(gunner, crew) is { } home && Transform(weapon).GridUid == home
            && (!TryComp<WGGunnerDutyComponent>(gunner, out var duty) || duty.AtConsole);
    }

    private void OnShot(EntityUid uid, WGCrewShipFireComponent component, AmmoShotEvent args)
    {
        foreach (var round in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(round, out var projectile))
                continue;
            var firing = EnsureComp<WGCrewShipFireComponent>(round);
            firing.Crew = component.Crew;
            firing.Launched = true;
            _projectiles.SetShooter(round, projectile, component.Crew);
        }
    }

    /// <summary>A crew round's fragments and mines spare whomever the round itself would have.</summary>
    public void InheritFire(EntityUid round, EntityUid fragment)
    {
        if (!TryComp<WGCrewShipFireComponent>(round, out var firing) || !firing.Launched)
            return;

        var inherited = EnsureComp<WGCrewShipFireComponent>(fragment);
        inherited.Crew = firing.Crew;
        inherited.Launched = true;
    }

    /// <summary>The crewman whose round or mine this is, or null when no crew fired it.</summary>
    public EntityUid? CrewOf(EntityUid? round)
    {
        return round is { } uid && TryComp<WGCrewShipFireComponent>(uid, out var firing) && firing.Launched ? firing.Crew : null;
    }

    /// <summary>Whether the blast of a crewman's round spares a hull, or something on or off one, as the round itself would.</summary>
    public bool SparedByBlast(EntityUid crewman, EntityUid target)
    {
        return ProtectedCrew(crewman, target, shipWeapon: true);
    }

    private void OnCollision(Entity<DamageableComponent> ent, ref PreventCollideEvent args)
    {
        if (ProtectedShot(args.OtherEntity, ent.Owner)
            || TryComp<ProjectileComponent>(args.OtherEntity, out var projectile) && projectile.Shooter is { } shooter
                && Protected(shooter, ent.Owner))
            args.Cancelled = true;
    }

    private void OnDamage(Entity<DamageableComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !args.Damage.AnyPositive())
            return;
        if (args.Origin is not { } origin)
        {
            ScaleBySkill(ent, ref args);
            return;
        }
        // Hitscan names its gun as the origin; the wielder is the one who shot.
        var shooter = TerminatingOrDeleted(origin) ? origin : _numob.Attacker(origin);
        if (args.Tool is { } tool && ProtectedShot(tool, ent.Owner) || Protected(origin, ent.Owner)
            || shooter != origin && Protected(shooter, ent.Owner))
        {
            args.Cancelled = true;
            return;
        }
        ScaleBySkill(ent, ref args);
        if (args.Tool is { } beam && HasComp<HitscanBasicDamageComponent>(beam))
            ReportBeamHit(ent.Owner, origin, args.Damage.GetTotal().Float());
        ReportMechHit(ent.Owner, origin);
        if (!HasComp<MobStateComponent>(ent))
            _rally.Tampered(ent.Owner, shooter);
    }

    /// <summary>Reports a free-flying mech's hit on a ship or anyone aboard as that ship coming under attack.</summary>
    private void ReportMechHit(EntityUid target, EntityUid origin)
    {
        if (Transform(target).GridUid is not { } grid || _alerts.FreeMechOf(origin) is not { } mech)
            return;
        var ev = new WGCrewHullHitEvent(grid, mech);
        RaiseLocalEvent(grid, ref ev, true);
    }

    /// <summary>
    /// NPC crew are frailer than players and hit softer, by their skill. Applied once per hit, to the body: the
    /// wound system then routes the scaled damage to the parts, and its inner passes are left alone. Victims
    /// without wounds are scaled in <see cref="OnDamageModify"/>, the only place their damage can be changed.
    /// </summary>
    private void ScaleBySkill(Entity<DamageableComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!HasComp<MobStateComponent>(ent) || !HasComp<WoundHostComponent>(ent) || _wounds.IsRouting(ent))
            return;

        var scale = SkillScale(ent, args.Origin);
        if (scale != 1f)
            args.Damage = args.Damage * scale;
    }

    /// <summary>Scales damage to a mob the wound system does not route, after armor, so crew skill reaches borgs and animals too.</summary>
    private void OnDamageModify(EntityUid uid, DamageableComponent component, DamageModifyEvent args)
    {
        if (!HasComp<MobStateComponent>(uid) || HasComp<WoundHostComponent>(uid) || !args.Damage.AnyPositive())
            return;

        var scale = SkillScale(uid, args.Origin);
        if (scale != 1f)
            args.Damage = args.Damage * scale;
    }

    /// <summary>A crew victim's frailty, else a crew attacker's softness against anyone who is not crew.</summary>
    private float SkillScale(EntityUid victim, EntityUid? origin)
    {
        if (TryComp<WGCrewComponent>(victim, out var crew) && !HasComp<ActorComponent>(victim))
            return WGCrewSkills.Of(crew).DamageTaken;

        if (origin is { } source && !TerminatingOrDeleted(source))
        {
            var attacker = _numob.Attacker(source);
            if (TryComp<WGCrewComponent>(attacker, out var dealer) && !HasComp<ActorComponent>(attacker))
                return WGCrewSkills.Of(dealer).DamageDealt;
        }

        return 1f;
    }

    /// <summary>Reports ship hitscan damage to a hull the way ship-weapon projectile impacts are reported.</summary>
    private void ReportBeamHit(EntityUid target, EntityUid gun, float damage)
    {
        if (!TryComp(target, out TransformComponent? xform) || !xform.Anchored || xform.GridUid is not { } grid
            || !_alerts.IsShipWeapon(gun) || Transform(gun).GridUid is not { } attacker || attacker == grid)
            return;
        var ev = new WGCrewHullHitEvent(grid, attacker, damage);
        RaiseLocalEvent(grid, ref ev, true);
    }

    /// <summary>Friendly-fire protection applies to autonomous crew, including allies outside their own group.</summary>
    public bool Protected(EntityUid shooter, EntityUid target)
    {
        return ProtectedShot(shooter, target)
            || !HasComp<ActorComponent>(shooter) && ProtectedCrew(shooter, target, shipWeapon: false);
    }

    /// <summary>
    /// Whether a crewman counts another as its ally, by the rule its own weapons are held to: its crew, and anyone
    /// authorized aboard or of a friendly faction, unless they attacked it or its crew.
    /// </summary>
    public bool IsCrewAlly(EntityUid crewman, EntityUid other)
    {
        return ProtectedCrew(crewman, other, shipWeapon: false);
    }

    private bool ProtectedShot(EntityUid source, EntityUid target)
    {
        return TryComp<WGCrewShipFireComponent>(source, out var firing)
            && (firing.Launched || !HasComp<ActorComponent>(firing.Crew))
            && ProtectedCrew(firing.Crew, target, shipWeapon: true);
    }

    private bool ProtectedCrew(EntityUid shooter, EntityUid target, bool shipWeapon)
    {
        // A blast also asks about what its own damage has just deleted, which has no transform left to read.
        if (!TryComp<WGCrewComponent>(shooter, out var crew) || Deleted(target))
            return false;
        if (_crew.SameCrew(shooter, target))
            return true;
        var home = _crew.HomeGrid(shooter, crew);
        // A ship round passes an allied hull, so it spares everyone aboard as well, attackers included: sparing the
        // hull alone shot them through its standing walls.
        if (shipWeapon && home is { } own && HasComp<MobStateComponent>(target)
            && Transform(target).GridUid is { } aboard && aboard != own && PassesHull(shooter, crew, own, aboard))
            return true;
        // Anyone who attacked this crew loses protection, whatever their company or faction.
        if (Attacked(shooter, crew, home, target))
            return false;
        EntityUid? alliedGrid = null;
        if (shipWeapon && home is { } ship
            && (HasComp<MapGridComponent>(target) ? target : Transform(target).GridUid) is { } grid)
        {
            var mob = HasComp<MobStateComponent>(target);
            if (grid == ship && !mob)
                return true;
            // A seized hull is no shelter, so its walls stop the rounds that hit those aboard.
            var hostile = HasComp<WGCrewSeizedHullComponent>(grid)
                || _objectives.IsAttackTarget(ship, crew.Group, grid)
                || _alerts.IsHostileShip(ship, crew.Group, grid)
                || _security.IsHostileDockingTarget(ship, crew.Group, grid);
            // Own and formation ships shelter their hulls and everyone aboard who hasn't attacked this crew.
            if (!hostile && (grid == ship || _escorts.AreInFormation(ship, grid)))
                return true;
            if (!mob)
            {
                if (hostile)
                    return false;
                alliedGrid = grid;
            }
        }
        if (_factions.IsEntityFriendly(shooter, target) || _security.IsAuthorized(shooter, target))
            return true;
        return alliedGrid is { } friendlyGrid
            && (_security.IsAuthorized(shooter, friendlyGrid) || _factions.IsEntityFriendly(shooter, friendlyGrid));
    }

    /// <summary>Whether this crew's ship rounds pass the structures of another ship.</summary>
    private bool PassesHull(EntityUid shooter, WGCrewComponent crew, EntityUid ship, EntityUid grid)
    {
        if (HasComp<WGCrewSeizedHullComponent>(grid) || _objectives.IsAttackTarget(ship, crew.Group, grid) || _alerts.IsHostileShip(ship, crew.Group, grid)
            || _security.IsHostileDockingTarget(ship, crew.Group, grid))
            return false;
        return _escorts.AreInFormation(ship, grid) || _security.IsAuthorized(shooter, grid)
            || _factions.IsEntityFriendly(shooter, grid);
    }

    /// <summary>Whether the target attacked this crewman or its crew, or was declared a hostile boarder.</summary>
    private bool Attacked(EntityUid shooter, WGCrewComponent crew, EntityUid? home, EntityUid target)
    {
        if (_crew.HasGrudge(shooter, target))
            return true;
        return home is { } grid && _alerts.IsSharedHostile(grid, crew.Group, target)
            || _security.IsHostileVisitor(shooter, target);
    }
}
