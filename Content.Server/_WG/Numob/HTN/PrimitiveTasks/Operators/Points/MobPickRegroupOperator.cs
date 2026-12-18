using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find the nearest ally beyond the minimum distance.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobPickRegroupOperator : MobPointOperator
{
    /// <summary>Distance to the nearest ally below which the mob does not move.</summary>
    [DataField]
    public float MinGain;

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Task.FromResult(PickAlly(owner));
    }

    private (bool Valid, Dictionary<string, object>? Effects) PickAlly(EntityUid owner)
    {
        if (Senses.Sense(owner)?.NearestAlly is not { } ally || !EntManager.TryGetComponent<TransformComponent>(ally, out var allyXform))
            return (false, null);

        var distance = (TransformSystem.GetWorldPosition(allyXform) - TransformSystem.GetWorldPosition(owner)).Length();
        if (distance <= MinGain)
            return (false, null);

        return Target(allyXform.Coordinates);
    }
}
