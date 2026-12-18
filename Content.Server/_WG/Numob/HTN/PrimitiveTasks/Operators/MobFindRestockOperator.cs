using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Pathfinding;
using System.Threading;
using System.Threading.Tasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Finds ammo for the held gun lying about or in a supply point, for a calm mob short of ammo.</summary>
[NumobRequires(typeof(MobInventoryComponent))]
public sealed partial class MobFindRestockOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobInventorySystem _inventory = default!;
    private MobItemUseSystem _items = default!;
    private PathfindingSystem _pathfinding = default!;

    /// <summary>Blackboard key the ammo goes in.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key the place to take it from goes in.</summary>
    [DataField]
    public string CoordinatesKey = NumobBlackboard.ItemCoordinates;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager))
            _items.NoteSeek(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), item);
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_inventory.TryFindRestock(owner, out var item)
            || !await _items.CanReach(owner, item, _pathfinding.GetFlags(blackboard), cancelToken))
            return (false, null);

        return (true, new Dictionary<string, object>
        {
            { Key, item },
            { CoordinatesKey, _items.TakeSpot(item) },
            { NumobBlackboard.TakeRange, _items.TakeRange(item) },
        });
    }
}
