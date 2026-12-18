using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find a route back home.</summary>
public sealed partial class MobPickHomeOperator : MobPointOperator, INumobRequirements
{
    /// <summary>Walks home to go dormant, inside its leash or not.</summary>
    [DataField]
    public bool Returning;

    /// <summary>Only off the home grid: walks back aboard, through docks, wherever it stands on the grid.</summary>
    [DataField]
    public bool OffGrid;

    public void GetRequirements(List<Type> required)
    {
        required.Add(Returning ? typeof(MobDormantComponent) : typeof(MobLeashComponent));
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (OffGrid)
        {
            var leash = EntManager.GetComponent<MobLeashComponent>(owner);
            // Over no tile of its own grid counts as off it: floating beside the hull.
            if (leash.HomeGrid is not { } homeGrid
                || EntManager.GetComponent<TransformComponent>(owner).GridUid == homeGrid && !Ai.IsAdrift(owner)
                && !Ai.InVacuum(owner))
                return (false, null);
        }
        else if (!Returning)
        {
            var xform = EntManager.GetComponent<TransformComponent>(owner);
            if (Ai.IsInsideLeash(owner, xform.GridUid, TransformSystem.GetMapCoordinates(owner, xform)))
                return (false, null);
        }

        return await GoHome(owner, blackboard, cancelToken);
    }
}
