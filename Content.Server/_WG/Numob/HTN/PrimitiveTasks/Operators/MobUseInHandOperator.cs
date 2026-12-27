using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Activate the held item and wait for completion.</summary>
[NumobRequires]
public sealed partial class MobUseInHandOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private SharedDoAfterSystem _doAfter = default!;
    private SharedInteractionSystem _interaction = default!;
    private MobItemUseSystem _items = default!;

    /// <summary>Blackboard key of the item to use.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key of the do-after the use started.</summary>
    [DataField]
    public string DoAfterKey = "ItemDoAfter";

    /// <summary>Blackboard key of the time spent on the use.</summary>
    [DataField]
    public string TimerKey = "ItemUseTimer";

    /// <summary>Blackboard key of how the mob stood when a treating use started.</summary>
    [DataField]
    public string ProgressKey = "ItemUseProgress";

    /// <summary>The use fails after this many seconds.</summary>
    [DataField]
    public float Timeout = 10f;

    /// <summary>The use treats the mob's own wounds: finishing it starts the mob's treat gap.</summary>
    [DataField]
    public bool Treat;

    /// <summary>With <see cref="Treat"/>, the treatment is out of a fight and starts the calm gap instead.</summary>
    [DataField]
    public bool Calm;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _doAfter = sysManager.GetEntitySystem<SharedDoAfterSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        ushort nextId = 0;
        var timer = blackboard.GetValueOrDefault<float>(TimerKey, _entManager) + frameTime;
        blackboard.SetValue(TimerKey, timer);
        if (timer >= Timeout)
            return HTNOperatorStatus.Failed;

        if (_entManager.TryGetComponent<DoAfterComponent>(owner, out var doAfter))
        {
            if (blackboard.TryGetValue<ushort>(DoAfterKey, out var running, _entManager))
            {
                return _doAfter.GetStatus(owner, running, null) switch
                {
                    DoAfterStatus.Running => HTNOperatorStatus.Continuing,
                    DoAfterStatus.Finished => Finish(owner, blackboard),
                    _ => HTNOperatorStatus.Failed,
                };
            }

            nextId = doAfter.NextId;
        }

        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) || !_entManager.EntityExists(item))
            return HTNOperatorStatus.Failed;

        if (Treat)
            blackboard.SetValue(ProgressKey, _items.Progress(owner));

        var used = _interaction.UseInHandInteraction(owner, item);
        if (doAfter != null && nextId != doAfter.NextId)
        {
            blackboard.SetValue(DoAfterKey, nextId);
            return HTNOperatorStatus.Continuing;
        }

        if (used)
            return Finish(owner, blackboard);

        _items.Reject(owner, item);
        return HTNOperatorStatus.Failed;
    }

    private HTNOperatorStatus Finish(EntityUid owner, NPCBlackboard blackboard)
    {
        if (!Treat)
            return HTNOperatorStatus.Finished;

        _items.Treated(owner, Calm);
        // A treatment that left the mob no better is no use: the item is set aside and allies may help instead.
        if (blackboard.TryGetValue<MobTreatProgress>(ProgressKey, out var before, _entManager)
            && !_items.Better(owner, before)
            && blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            && _entManager.EntityExists(item))
        {
            _items.Reject(owner, item);
            _items.SelfCareFailed(owner);
        }

        return HTNOperatorStatus.Finished;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<ushort>(DoAfterKey);
        blackboard.Remove<float>(TimerKey);
        blackboard.Remove<MobTreatProgress>(ProgressKey);
    }
}
