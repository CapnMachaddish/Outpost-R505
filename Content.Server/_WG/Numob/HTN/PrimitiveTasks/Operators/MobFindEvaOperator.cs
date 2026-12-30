using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Pathfinding;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Picks the next piece of pressure gear aboard for a crewman to fetch, or with <see cref="Return"/> the next piece
/// it wears that goes back to its storage, and puts it on the blackboard.
/// </summary>
[NumobRequires(typeof(MobEvaGearComponent))]
public sealed partial class MobFindEvaOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobEvaGearSystem _eva = default!;
    private MobItemUseSystem _items = default!;
    private PathfindingSystem _pathfinding = default!;

    /// <summary>Picks worn gear to put back, not gear to fetch.</summary>
    [DataField]
    public bool Return;

    /// <summary>Blackboard key the piece goes in.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key the place to walk to goes in.</summary>
    [DataField]
    public string CoordinatesKey = NumobBlackboard.ItemCoordinates;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _eva = sysManager.GetEntitySystem<MobEvaGearSystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!Return && blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager))
            _items.NoteSeek(owner, item);
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        EntityUid item;
        if (Return)
        {
            if (!_eva.TryFindReturn(owner, out item, out var storage))
                return (false, null);

            return (true, new Dictionary<string, object>
            {
                { Key, item },
                { CoordinatesKey, storage },
            });
        }

        if (!_eva.TryFind(owner, out item))
            return (false, null);

        if (!await _items.CanReach(owner, item, _pathfinding.GetFlags(blackboard), cancelToken))
        {
            _eva.ReleaseClaim(owner, item);
            return (false, null);
        }

        return (true, new Dictionary<string, object>
        {
            { Key, item },
            { CoordinatesKey, _items.TakeSpot(item) },
            { NumobBlackboard.TakeRange, _items.TakeRange(item) },
        });
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        // A fetch that failed on the way leaves the piece to the rest of the crew, and this crewman tries others.
        if (!Return && PlanFailed(blackboard)
            && blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            && blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var owner, _entManager))
            _eva.FetchFailed(owner, item);

        blackboard.Remove<EntityUid>(Key);
    }
}
