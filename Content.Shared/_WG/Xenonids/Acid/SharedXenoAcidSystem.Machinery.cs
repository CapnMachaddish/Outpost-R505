using Content.Shared._WG.RMCCore.Map;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Projectile;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Mech.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.Acid;

/// <summary>Corrosive projectiles leave a removable film on solid targets.</summary>
[RegisterComponent]
public sealed partial class WGMachineAcidOnHitComponent : Component;

/// <summary>Acid splatters and gas coat vehicles on contact. Gas also reaches adjacent wall faces.</summary>
[RegisterComponent]
public sealed partial class WGAcidContactComponent : Component
{
    [DataField] public bool Gas;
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

    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private RMCMapSystem _map = default!;

    private static readonly Direction[] Sides = { Direction.North, Direction.East, Direction.South, Direction.West };
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private int _acidGeneration;
    private const float MachineDamage = 4.5f;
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
    }

    private void OnMachineHit(Entity<WGMachineAcidOnHitComponent> ent, ref ProjectileHitEvent args)
    {
        if (!args.Handled)
            CoatSurface(args.Target, ent.Owner);
    }

    private void OnAcidContact(Entity<WGAcidContactComponent> ent, ref StartCollideEvent args)
    {
        // Ordinary buckle vehicles already take the gas's own vehicle damage.
        if (ent.Comp.Gas && HasComp<VehicleComponent>(args.OtherEntity))
            return;

        CoatSurface(args.OtherEntity, ent.Owner);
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

    /// <summary>Use normal armour and pilot rules for mechs, frame integrity for vehicles and structural pulses for walls.</summary>
    private void UpdateMachineAcid(TimeSpan now)
    {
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
            else if (HasComp<HardpointSlotsComponent>(uid))
                _hardpoints.DamageHardpoint(uid, uid, MachineDamage);
            else
                _damageable.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Heat"] = MachineDamage } });

            if (--acid.TicksLeft == 0)
                RemCompDeferred<WGMachineAcidComponent>(uid);
        }
    }
}
