using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Load the selected ammo and ready the gun.</summary>
[NumobRequires(typeof(MobInventoryComponent))]
public sealed partial class MobReloadOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private NumobSystem _ai = default!;
    private MobBarkSystem _bark = default!;
    private MobInventorySystem _inventory = default!;
    private MobSquadSystem _squad = default!;

    /// <summary>Blackboard key of the ammo to load.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _bark = sysManager.GetEntitySystem<MobBarkSystem>();
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobInventoryComponent>(owner, out var comp)
            || !_inventory.TryGetHeldGun(owner, out var gun)
            || !_inventory.NeedsAmmo(gun)
                && !(blackboard.TryGetValue<EntityUid>(Key, out var found, _entManager) && found != gun))
            return;

        comp.ReloadAt = _timing.CurTime + comp.ReloadTime;
        comp.Loaded = false;
        _bark.TryBark(owner, MobBarkKind.Reload);
        _squad.RequestSupport(owner);
        _squad.ReleaseWaiter(owner);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobInventoryComponent>(owner, out var comp)
            || !_inventory.TryGetHeldGun(owner, out var gun))
            return HTNOperatorStatus.Failed;

        var now = _timing.CurTime;
        if (now < comp.ReloadAt)
            return HTNOperatorStatus.Continuing;

        // A tube full of spent shells reads as full, so they go first.
        _inventory.ClearSpent(owner, gun);
        if (blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            && item != gun
            && _entManager.EntityExists(item)
            && !_inventory.IsFull(gun))
        {
            var early = !_inventory.NeedsAmmo(gun);
            if (!_inventory.Load((owner, comp), gun, item))
                return HTNOperatorStatus.Failed;

            if (!comp.Loaded)
                _ai.Log(owner, MobDecisionKind.Reload, null, early ? 1f : 0f);

            comp.Loaded = true;

            if (_inventory.TakesLooseRounds(gun) && !_inventory.IsFull(gun)
                && _inventory.TryFindAmmo(owner, gun, out var next))
            {
                blackboard.SetValue(Key, next);
                comp.ReloadAt = now + comp.RoundTime;
                return HTNOperatorStatus.Continuing;
            }
        }

        // The gun itself on the blackboard: a bottomless mob refills it, any other racks it.
        if (item == gun && _inventory.NeedsAmmo(gun) && _inventory.RefillBottomless(owner, gun))
            _ai.Log(owner, MobDecisionKind.Reload, null, 0f);

        _inventory.Ready(owner, gun);
        return HTNOperatorStatus.Finished;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (status != HTNOperatorStatus.Finished && _inventory.TryGetHeldGun(owner, out var gun))
            _inventory.Ready(owner, gun);
    }
}
