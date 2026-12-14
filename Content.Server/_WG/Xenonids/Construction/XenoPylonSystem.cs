using Content.Server._WG.RMCCore.Damage;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Events;
using Content.Server.Mind;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Construction;
using Content.Shared._WG.Xenonids.Egg;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Tag;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Xenonids.Construction;

public sealed partial class XenoPylonSystem : SharedXenoPylonSystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private XenoEvolutionSystem _evolution = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private RMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private TagSystem _tagSystem = default!;

    private static readonly ProtoId<TagPrototype> Larva = "RMCXenoLarva";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HiveCoreComponent, DestructionEventArgs>(OnHiveCoreDestruction);

        SubscribeLocalEvent<XenoComponent, GhostRoleSpawnerUsedEvent>(OnXenoSpawnerUsed);

        SubscribeLocalEvent<XenoHiveCoreRoleComponent, MapInitEvent>(OnCoreRoleMapInit);
        SubscribeLocalEvent<XenoHiveCoreRoleComponent, GhostRoleSpawnerUsedEvent>(OnCoreRoleSpawnerUsed);

        SubscribeLocalEvent<HiveCoreComponent, StepTriggerAttemptEvent>(OnHiveCoreStepTriggerAttempt);
        SubscribeLocalEvent<HiveCoreComponent, StepTriggeredOffEvent>(OnHiveCoreStepTriggered);
    }

    private void OnHiveCoreDestruction(Entity<HiveCoreComponent> ent, ref DestructionEventArgs args)
    {
        if (_hive.GetHive(ent.Owner) is { } hive &&
            _gameTicker.RoundDuration() > hive.Comp.PreSetupCutoff)
        {
            hive.Comp.NewCoreAt = _timing.CurTime + hive.Comp.NewCoreCooldown;
            hive.Comp.AnnouncedHiveCoreCooldownOver = false;
        }
    }

    private void OnXenoSpawnerUsed(Entity<XenoComponent> xeno, ref GhostRoleSpawnerUsedEvent args)
    {
        _hive.SetSameHive(args.Spawner, xeno.Owner);

        if (TryComp(args.Spawner, out HiveLesserSpawnerComponent? core))
            core.LiveLesserDrones.Add(xeno);
    }

    private void OnCoreRoleMapInit(Entity<XenoHiveCoreRoleComponent> ent, ref MapInitEvent args)
    {
        _ghostRole.UpdateAllEui();
    }

    private void OnCoreRoleSpawnerUsed(Entity<XenoHiveCoreRoleComponent> ent, ref GhostRoleSpawnerUsedEvent args)
    {
        ent.Comp.Core = args.Spawner;
    }

    private void UpdateGhostRoles(Entity<HiveLesserSpawnerComponent, GhostRoleMobSpawnerComponent> coreEnt)
    {
        var (uid, core, spawner) = coreEnt;
        var previousCount = core.LiveLesserDrones.Count;
        for (var i = previousCount - 1; i >= 0; i--)
        {
            var drone = core.LiveLesserDrones[i];
            if (TerminatingOrDeleted(drone) ||
                !HasComp<XenoComponent>(drone) ||
                _mobState.IsDead(drone))
            {
                core.LiveLesserDrones.RemoveSwap(i);
                core.CurrentLesserDrones = Math.Max(0, core.CurrentLesserDrones - 1);
            }
        }

        _ghostRole.SetCurrent((uid, spawner), core.LiveLesserDrones.Count);

        if (_hive.GetHive(uid) is not { } hive || hive.Comp.CurrentQueen is not { } queen ||
            TerminatingOrDeleted(queen) || _mobState.IsDead(queen))
        {
            _ghostRole.SetAvailable((uid, spawner), 0);
            return;
        }

        var time = _timing.CurTime;
        var lostDrone = core.LiveLesserDrones.Count < previousCount;
        if (lostDrone || time >= core.NextLesserDroneAt)
        {
            var hasOvipositor = HasComp<XenoAttachedOvipositorComponent>(queen);
            core.NextLesserDroneAt = time + (hasOvipositor ? core.NextLesserDroneOviCooldown : core.NextLesserDroneCooldown * 2);
            if (!lostDrone)
            {
                var living = _evolution.GetLiving<XenoComponent>(x => x.Comp.CountedInSlots && _hive.IsMember(x.Owner, hive));
                core.MaxLesserDrones = Math.Max(core.MinimumLesserDrones, living / core.XenosPerLesserDrone);
                core.CurrentLesserDrones = Math.Min(core.MaxLesserDrones, core.CurrentLesserDrones + 1);
            }
        }

        _ghostRole.SetAvailable((uid, spawner), core.CurrentLesserDrones);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        // TODO RMC14 lesser drone job bans
        // TODO RMC14 30 second delay to grabbing the next lesser drone role
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<HiveLesserSpawnerComponent>();
        while (query.MoveNext(out var uid, out var core))
        {
            if (TryComp(uid, out GhostRoleMobSpawnerComponent? spawner))
                UpdateGhostRoles((uid, core, spawner));

            if (TryComp(uid, out DamageableComponent? damageable) &&
                damageable.TotalDamage > FixedPoint2.Zero &&
                time >= core.HealAt)
            {
                core.HealAt = time + core.HealEvery;
                var damage = -_rmcDamageable.DistributeTypesTotal((uid, damageable), core.Heal);
                _damageable.TryChangeDamage(uid, damage);
            }
        }
    }

    private void OnHiveCoreStepTriggerAttempt(Entity<HiveCoreComponent> core, ref StepTriggerAttemptEvent args)
    {
        if (CanTrigger(args.Tripper))
            args.Continue = true;
    }

    private bool CanTrigger(EntityUid user)
    {
        return _tagSystem.HasTag(user, Larva) && (_mobState.IsDead(user) || _mind.GetMind(user) == null);
    }

    private void OnHiveCoreStepTriggered(Entity<HiveCoreComponent> core, ref StepTriggeredOffEvent args)
    {
        var tripper = args.Tripper;
        if (CanTrigger(tripper))
        {
            var othersFilter = Filter.Pvs(core);
            foreach (var other in othersFilter.Recipients)
            {
                if (other.AttachedEntity is not { } otherEnt)
                    continue;

                _popup.PopupEntity(Loc.GetString("rmc-xeno-larva-recovered", ("larva", Identity.Name(tripper, EntityManager, otherEnt))),
                core, othersFilter, true, PopupType.Medium);
            }
            _hive.ChangeBurrowedLarva(1);
            QueueDel(tripper);
        }
    }
}
