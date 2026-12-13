using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Mech.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.Acid;

/// <summary>Charged spit coats the chassis it hits.</summary>
[RegisterComponent]
public sealed partial class WGMachineAcidOnHitComponent : Component;

/// <summary>One removable coating, with its own attached visual and eight damage ticks.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGMachineAcidComponent : Component
{
    [AutoPausedField] public TimeSpan NextTick;
    public int TicksLeft = 8;
    public EntityUid Visual;
}

/// <summary>Finishes wiping the original coating off the outside of a chassis.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCleanMachineAcidEvent : SimpleDoAfterEvent
{
    [DataField] public NetEntity Visual;
}

public abstract partial class SharedXenoAcidSystem
{
    [Dependency] private RMCVehicleSystem _vehicles = default!;

    private const float MachineDamage = 4.5f;
    private static readonly TimeSpan MachineInterval = TimeSpan.FromSeconds(1);

    private void InitializeMachineAcid()
    {
        SubscribeLocalEvent<WGMachineAcidOnHitComponent, ProjectileHitEvent>(OnMachineHit);
        SubscribeLocalEvent<WGMachineAcidComponent, GetVerbsEvent<Verb>>(OnCleanMachineVerb);
        SubscribeLocalEvent<WGMachineAcidComponent, WGCleanMachineAcidEvent>(OnCleanMachine);
        SubscribeLocalEvent<WGMachineAcidComponent, ComponentShutdown>(OnMachineAcidShutdown);
    }

    private void OnMachineHit(Entity<WGMachineAcidOnHitComponent> ent, ref ProjectileHitEvent args)
    {
        if (!args.Handled)
            CoatMachine(args.Target);
    }

    /// <summary>Hits during the coating neither stack nor extend it.</summary>
    public void CoatMachine(EntityUid target)
    {
        if (_net.IsClient || TerminatingOrDeleted(target) || HasComp<WGMachineAcidComponent>(target))
            return;

        EntityUid? driver;
        if (TryComp<MechComponent>(target, out var mech))
            driver = mech.PilotSlot.ContainedEntity;
        else if (HasComp<HardpointSlotsComponent>(target) && HasComp<HardpointIntegrityComponent>(target))
            driver = HasComp<RMCVehicleComponent>(target) ? _vehicles.GetOperatorOrNull(target) : null;
        else
            return;

        var acid = AddComp<WGMachineAcidComponent>(target);
        acid.Visual = SpawnAttachedTo("XenoAcidNormal", target.ToCoordinates());
        acid.NextTick = _timing.CurTime + MachineInterval;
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
                new WGCleanMachineAcidEvent { Visual = GetNetEntity(ent.Comp.Visual) }, ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                DistanceThreshold = 2f,
            }),
        });
    }

    private void OnCleanMachine(Entity<WGMachineAcidComponent> ent, ref WGCleanMachineAcidEvent args)
    {
        if (args.Cancelled || args.Handled || args.Visual != GetNetEntity(ent.Comp.Visual) ||
            _container.IsEntityInContainer(args.User))
            return;

        args.Handled = true;
        RemComp<WGMachineAcidComponent>(ent);
    }

    private void OnMachineAcidShutdown(Entity<WGMachineAcidComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.Visual);
    }

    /// <summary>Use the mech's normal armor and pilot damage rules or the vehicle's frame integrity.</summary>
    private void UpdateMachineAcid(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGMachineAcidComponent>();
        while (query.MoveNext(out var uid, out var acid))
        {
            if (now < acid.NextTick)
                continue;

            acid.NextTick += MachineInterval;
            if (HasComp<MechComponent>(uid))
                _damageable.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Heat"] = MachineDamage } });
            else
                _hardpoints.DamageHardpoint(uid, uid, MachineDamage);

            if (--acid.TicksLeft == 0)
                RemCompDeferred<WGMachineAcidComponent>(uid);
        }
    }
}
