using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Picks a hurt ally the mob can't safely walk to and a carried item to throw to it.</summary>
[NumobRequires(typeof(MobAidComponent))]
public sealed partial class MobFindThrowAidOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;

    private MobAidSystem _aid = default!;
    private MobItemUseSystem _items = default!;
    private NumobSystem _ai = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>Blackboard key the item is written to.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key the place to take the item from is written to.</summary>
    [DataField]
    public string CoordinatesKey = NumobBlackboard.ItemCoordinates;

    /// <summary>Blackboard key the ally is written to.</summary>
    [DataField]
    public string AllyKey = "ThrowAlly";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _aid = sysManager.GetEntitySystem<MobAidSystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.TryGetValue<EntityUid>(AllyKey, out var ally, _entManager) && _entManager.EntityExists(ally))
            _ai.Log(owner, MobDecisionKind.Aid, _transform.GetMapCoordinates(ally));
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_aid.TryFindThrow(owner, out var ally, out var item))
            return InvalidPlan;

        return Plan(true, new Dictionary<string, object>
        {
            { Key, item },
            { CoordinatesKey, _items.TakeSpot(item) },
            { NumobBlackboard.TakeRange, _items.TakeRange(item) },
            { AllyKey, ally },
        });
    }
}
