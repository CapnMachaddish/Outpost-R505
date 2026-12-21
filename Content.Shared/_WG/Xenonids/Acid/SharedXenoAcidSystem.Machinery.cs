using Content.Shared._WG.RMCCore.Map;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Projectile;
using Content.Shared._WG.Xenonids.Projectile.Spit;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Mech.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Physics.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.Acid;

/// <summary>Corrosive projectiles leave a removable film on solid targets.</summary>
[RegisterComponent]
public sealed partial class WGMachineAcidOnHitComponent : Component
{
    /// <summary>Ordinary spit corrodes chassis but only stains walls.</summary>
    [DataField] public bool MachinesOnly;
}

/// <summary>Acid splatters and gas coat vehicles on contact. Gas also reaches adjacent wall faces.</summary>
[RegisterComponent]
public sealed partial class WGAcidContactComponent : Component
{
    [DataField] public bool Gas;
    [DataField] public bool Bombardment;
}

/// <summary>One exposure timer per chassis, even if several gas tiles overlap it.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGBombardExposureComponent : Component
{
    [AutoPausedField] public TimeSpan NextTick;
}

/// <summary>Acid locks the drive of a vehicle or slows the legs of a mech.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGAcidSnareComponent : Component
{
    [AutoPausedField] public TimeSpan Until;
}

/// <summary>One eight-second coating with a generation for delayed cleaning.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGMachineAcidComponent : Component
{
    [AutoPausedField] public TimeSpan NextTick;
    public int TicksLeft = 8;
    public int Generation;
    public EntityUid? Source;
    public bool Wall;
}

/// <summary>An accepted projectile hit on an already corroding surface changes only its appearance.</summary>
[ByRefEvent]
public readonly record struct WGAcidRehitEvent(EntityUid Source);

/// <summary>Finishes wiping the original coating off the outside of a chassis.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCleanMachineAcidEvent : SimpleDoAfterEvent
{
    [DataField] public int Generation;
}

public abstract partial class SharedXenoAcidSystem
{
    [Dependency] private RMCVehicleSystem _vehicles = default!;
    [Dependency] private VehicleWheelSystem _wheels = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    private readonly HashSet<EntityUid> _gasContacts = new();

    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private RMCMapSystem _map = default!;

    private static readonly Direction[] Sides = { Direction.North, Direction.East, Direction.South, Direction.West };
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private int _acidGeneration;
    private const int MechDamage = 24;
    private const float FrameDamage = 32f;
    private const float WheelDamage = 10f;
    private const int WallPulseInterval = 4;
    private const float WallDamage = 36f;
    private static readonly TimeSpan MachineInterval = TimeSpan.FromSeconds(1);

    private void InitializeMachineAcid()
    {
        SubscribeLocalEvent<WGMachineAcidOnHitComponent, ProjectileHitEvent>(OnMachineHit, after: [typeof(XenoProjectileSystem)]);
        SubscribeLocalEvent<WGAcidContactComponent, StartCollideEvent>(OnAcidContact);
        SubscribeLocalEvent<WGAcidContactComponent, MapInitEvent>(OnGasInit);
        SubscribeLocalEvent<WGMachineAcidComponent, GetVerbsEvent<Verb>>(OnCleanMachineVerb);
        SubscribeLocalEvent<WGMachineAcidComponent, WGCleanMachineAcidEvent>(OnCleanMachine);
        SubscribeLocalEvent<WGAcidSnareComponent, VehicleCanRunEvent>(OnSnaredVehicle);
        SubscribeLocalEvent<WGAcidSnareComponent, RefreshMovementSpeedModifiersEvent>(OnSnaredMech);
    }

    private void OnMachineHit(Entity<WGMachineAcidOnHitComponent> ent, ref ProjectileHitEvent args)
    {
        // Payloads validate their own minimum and maximum travel distances before coating.
        if (!args.Handled && !HasComp<WGAcidPayloadComponent>(ent) && (!ent.Comp.MachinesOnly || !IsAcidWall(args.Target)))
            CoatSurface(args.Target, ent.Owner);
    }

    private void OnAcidContact(Entity<WGAcidContactComponent> ent, ref StartCollideEvent args)
    {
        // Ordinary buckle vehicles already take the gas's own vehicle damage.
        if (ent.Comp.Gas && HasComp<VehicleComponent>(args.OtherEntity))
            return;

        CoatSurface(args.OtherEntity, ent.Owner);
        if (!_net.IsClient && ent.Comp.Bombardment && IsAcidChassis(args.OtherEntity) &&
            !HasComp<WGBombardExposureComponent>(args.OtherEntity))
            AddComp(args.OtherEntity, new WGBombardExposureComponent { NextTick = _timing.CurTime + MachineInterval });
    }

    private void OnGasInit(Entity<WGAcidContactComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || !ent.Comp.Gas)
            return;

        // Static gas and walls never generate collision events against each other.
        foreach (var direction in Sides)
        {
            var anchored = _map.GetAnchoredEntitiesEnumerator(ent.Owner, direction);
            while (anchored.MoveNext(out var uid))
            {
                if (IsAcidWall(uid))
                    CoatSurface(uid, ent.Owner);
            }
        }
    }

    /// <summary>The server additionally checks for a destruction threshold on the wall.</summary>
    protected virtual bool IsAcidWall(EntityUid uid) => Transform(uid).Anchored && _tags.HasTag(uid, WallTag);

    /// <summary>Restrict ranged corrosion to exposed chassis and damageable walls, never general scenery or inventory.</summary>
    public bool IsAcidSurface(EntityUid target)
    {
        if (TerminatingOrDeleted(target) || HasComp<XenoComponent>(target) ||
            TryComp<CorrodibleComponent>(target, out var rules) && !rules.IsCorrodible)
            return false;

        return (HasComp<HardpointSlotsComponent>(target) && HasComp<HardpointIntegrityComponent>(target) ||
                HasComp<DamageableComponent>(target) &&
                (HasComp<MechComponent>(target) || HasComp<VehicleComponent>(target) || IsAcidWall(target))) &&
               !_container.IsEntityInContainer(target);
    }

    /// <summary>Hits during the coating neither stack nor extend it. A deliberate wall melt takes precedence.</summary>
    public void CoatSurface(EntityUid target, EntityUid? source = null)
    {
        if (_net.IsClient || !IsAcidSurface(target) ||
            IsMelted(target) || source is { } attacker && _hive.FromSameHive(attacker, target))
            return;

        if (HasComp<WGMachineAcidComponent>(target))
        {
            if (source is { } shot && HasComp<ProjectileComponent>(shot))
            {
                var hit = new WGAcidRehitEvent(shot);
                RaiseLocalEvent(target, ref hit);
            }
            return;
        }

        var acid = new WGMachineAcidComponent
        {
            Source = source,
            Wall = IsAcidWall(target),
            Generation = ++_acidGeneration,
            NextTick = _timing.CurTime + MachineInterval,
        };
        AddComp(target, acid);
        EntityUid? driver = TryComp<MechComponent>(target, out var mech) ? mech.PilotSlot.ContainedEntity :
            HasComp<RMCVehicleComponent>(target) ? _vehicles.GetOperatorOrNull(target) : null;
        if (driver is { } pilot)
            _popup.PopupEntity(Loc.GetString("wg-xeno-machine-acid-warning"), pilot, pilot, PopupType.LargeCaution);
    }

    private void OnCleanMachineVerb(Entity<WGMachineAcidComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || _container.IsEntityInContainer(args.User) || HasComp<XenoComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-xeno-machine-acid-clean"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, 2f,
                new WGCleanMachineAcidEvent { Generation = ent.Comp.Generation }, ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                DistanceThreshold = 2f,
            }),
        });
    }

    private void OnCleanMachine(Entity<WGMachineAcidComponent> ent, ref WGCleanMachineAcidEvent args)
    {
        if (args.Cancelled || args.Handled || args.Generation != ent.Comp.Generation ||
            _container.IsEntityInContainer(args.User))
            return;

        args.Handled = true;
        RemComp<WGMachineAcidComponent>(ent);
    }

    /// <summary>Exposed mechs and vehicles with a damageable frame, including piloted mechs with MobState.</summary>
    public bool IsAcidChassis(EntityUid target) =>
        (HasComp<MechComponent>(target) || HasComp<HardpointSlotsComponent>(target)) && IsAcidSurface(target);

    /// <summary>Apply a direct acid impact separately from the removable coating.</summary>
    public void DamageChassis(EntityUid target, int mech, float frame, EntityUid? source = null)
    {
        if (HasComp<HardpointSlotsComponent>(target))
            _hardpoints.DamageHardpoint(target, target, frame);
        else if (HasComp<MechComponent>(target))
            _damageable.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Structural"] = mech } },
                ignoreResistances: true, origin: source);
    }

    /// <summary>Only a chassis still touching bombardment gas takes the extra pulse.</summary>
    private void UpdateExposure(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGBombardExposureComponent>();
        while (query.MoveNext(out var uid, out var gas))
        {
            if (now < gas.NextTick)
                continue;

            _gasContacts.Clear();
            _physics.GetContactingEntities(uid, _gasContacts);
            if (!InBombardmentGas(uid) || !IsAcidChassis(uid))
            {
                RemCompDeferred<WGBombardExposureComponent>(uid);
                continue;
            }

            gas.NextTick = now + MachineInterval;
            DamageChassis(uid, 12, 16);
        }
    }

    private bool InBombardmentGas(EntityUid uid)
    {
        // A sleeping contact can survive a teleport. Check the current bounds before applying a pulse.
        var bounds = _lookup.GetWorldAABB(uid);
        foreach (var contact in _gasContacts)
        {
            if (TryComp<WGAcidContactComponent>(contact, out var acid) && acid.Bombardment &&
                _transform.GetMapId(uid) == _transform.GetMapId(contact) && bounds.Intersects(_lookup.GetWorldAABB(contact)))
                return true;
        }
        return false;
    }

    /// <summary>Reapplying a snare cannot shorten a longer one.</summary>
    public void SnareChassis(EntityUid uid, TimeSpan duration)
    {
        if (_net.IsClient || !IsAcidChassis(uid))
            return;

        var until = _timing.CurTime + duration;
        var snare = EnsureComp<WGAcidSnareComponent>(uid);
        if (until <= snare.Until)
            return;
        snare.Until = until;
        RefreshDrive(uid);
    }

    private void RefreshDrive(EntityUid uid)
    {
        if (TryComp<RMCVehicleComponent>(uid, out var vehicle))
            _vehicles.RefreshCanRun((uid, vehicle));
        else if (HasComp<MechComponent>(uid))
            _movement.RefreshMovementSpeedModifiers(uid);
    }

    private void OnSnaredVehicle(Entity<WGAcidSnareComponent> ent, ref VehicleCanRunEvent args) => args.CanRun = false;

    private void OnSnaredMech(Entity<WGAcidSnareComponent> ent, ref RefreshMovementSpeedModifiersEvent args) =>
        args.ModifySpeed(0.5f);

    private void UpdateSnares(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGAcidSnareComponent>();
        while (query.MoveNext(out var uid, out var snare))
        {
            if (now < snare.Until)
                continue;

            RemComp<WGAcidSnareComponent>(uid);
            RefreshDrive(uid);
        }
    }

    /// <summary>Corrode the chassis itself. Small heat ticks would be entirely absorbed by industrial armour.</summary>
    private void UpdateMachineAcid(TimeSpan now)
    {
        UpdateExposure(now);
        UpdateSnares(now);
        var query = EntityQueryEnumerator<WGMachineAcidComponent>();
        while (query.MoveNext(out var uid, out var acid))
        {
            if (now < acid.NextTick)
                continue;

            acid.NextTick += MachineInterval;
            if (acid.Wall)
            {
                // Steel walls absorb the first 10/20/30 points of each hit, depending on tier.
                if (acid.TicksLeft % WallPulseInterval == 0)
                    _damageable.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Structural"] = WallDamage } });
            }
            else if (HasComp<HardpointSlotsComponent>(uid) || HasComp<MechComponent>(uid))
            {
                DamageChassis(uid, MechDamage, FrameDamage);
                _wheels.DamageWheelsCorrosive(uid, WheelDamage, 0.5f);
            }
            else
                _damageable.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Heat"] = 12 } });

            if (--acid.TicksLeft == 0)
                RemCompDeferred<WGMachineAcidComponent>(uid);
        }
    }
}
