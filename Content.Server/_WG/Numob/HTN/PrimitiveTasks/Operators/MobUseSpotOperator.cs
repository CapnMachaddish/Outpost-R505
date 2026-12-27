using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Starts using the idle spot the mob walked to and writes how long it stays there.</summary>
[NumobRequires(typeof(MobHauntComponent))]
public sealed partial class MobUseSpotOperator : MobOperator
{
    private MobSpotSystem _spots = default!;

    /// <summary>Blackboard key the stay goes in, in seconds.</summary>
    [DataField]
    public string IdleKey = "IdleTime";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _spots = sysManager.GetEntitySystem<MobSpotSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_spots.Use(owner, out var stay))
            return HTNOperatorStatus.Failed;

        blackboard.SetValue(IdleKey, stay);
        return HTNOperatorStatus.Finished;
    }
}
