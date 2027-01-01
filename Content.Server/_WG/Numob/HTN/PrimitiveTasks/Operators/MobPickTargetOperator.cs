using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Track a visible hostile or use its last known position.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobPickTargetOperator : MobOperator, IMobPlanPurpose
{
    MobPlanPurpose IMobPlanPurpose.Purpose => Key == NumobBlackboard.Target ? MobPlanPurpose.CombatTarget : MobPlanPurpose.None;

    private NumobSystem _ai = default!;
    private MobSensesSystem _senses = default!;

    /// <summary>Blackboard key the hostile goes in.</summary>
    [DataField]
    public string Key = NumobBlackboard.Target;

    /// <summary>Blackboard key the hostile's position goes in.</summary>
    [DataField]
    public string KeyCoordinates = NumobBlackboard.TargetCoordinates;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_senses.Sense(owner) is not { Hostile: { } target } senses)
            return InvalidPlan;

        EntityCoordinates coordinates;
        if (senses.HostileVisible)
            coordinates = new EntityCoordinates(target, Vector2.Zero);
        else if (_ai.ToMap(senses.HostilePosition).MapId != MapId.Nullspace)
            coordinates = senses.HostilePosition;
        else if (_ai.ToMap(senses.LastSeenPosition).MapId != MapId.Nullspace)
            coordinates = senses.LastSeenPosition;
        else
            return InvalidPlan;

        return Plan(true, new Dictionary<string, object>
        {
            { Key, target },
            { KeyCoordinates, coordinates },
        });
    }
}
