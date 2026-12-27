using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Pathfinding;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Reads the body or item the mob means to gather from and where to go for it, and drops one it can't reach.
/// </summary>
[NumobRequires(typeof(MobLootComponent))]
public sealed partial class MobFindLootOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobItemUseSystem _items = default!;
    private MobLootSystem _loot = default!;
    private MobHazardSystem _hazards = default!;
    private NumobSystem _ai = default!;
    private PathfindingSystem _pathfinding = default!;

    /// <summary>Blackboard key the body or item goes in.</summary>
    [DataField]
    public string Key = "LootTarget";

    /// <summary>Blackboard key the place to go to goes in.</summary>
    [DataField]
    public string CoordinatesKey = "LootCoordinates";

    /// <summary>How close to the body or item a path has to get for it to count as reachable.</summary>
    [DataField]
    public float Range = 1.5f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
        _loot = sysManager.GetEntitySystem<MobLootSystem>();
        _hazards = sysManager.GetEntitySystem<MobHazardSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.TryGetValue<EntityUid>(Key, out var target, _entManager)
            && _entManager.TryGetComponent<MobLootComponent>(owner, out var loot))
            _loot.NoteSeek((owner, loot), target);
    }

    /// <summary>A walk to the loot that failed on the way leaves it alone too, as a path that was never found does.</summary>
    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!PlanFailed(blackboard) || !WalkFailed(blackboard, _entManager)
            || !blackboard.TryGetValue<EntityUid>(Key, out var target, _entManager)
            || !_entManager.TryGetComponent<MobLootComponent>(owner, out var loot))
            return;

        loot.Done.Add(target);
        if (_items.TryGetSupplyPoint(target, out var point))
            loot.Done.Add(point);
        loot.Body = null;
        loot.Item = null;
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobLootComponent>(owner, out var loot)
            || (loot.Body ?? loot.Item) is not { } target
            || !_entManager.EntityExists(target)
            || _loot.InSeekGap(loot, target))
            return (false, null);

        var spot = _items.TakeSpot(target);
        // Loot on ground the mob knows hurts, which its walk would stop short of, waits for a later look.
        if (_hazards.IsHazard(owner, spot))
        {
            _loot.NoteSeek((owner, loot), target);
            return (false, null);
        }

        _ai.Tally(NumobStat.Paths);
        var path = await _pathfinding.GetPath(owner, _entManager.GetComponent<TransformComponent>(owner).Coordinates,
            spot, Range, cancelToken, _pathfinding.GetFlags(blackboard));
        if (cancelToken.IsCancellationRequested)
            return (false, null);

        if (path.Result != PathResult.Path)
        {
            // Left alone from now on, with the storage it is in, so the mob moves on to what it can reach.
            loot.Done.Add(target);
            if (_items.TryGetSupplyPoint(target, out var point))
                loot.Done.Add(point);

            loot.Body = null;
            loot.Item = null;
            return (false, null);
        }

        return (true, new Dictionary<string, object>
        {
            { Key, target },
            { CoordinatesKey, spot },
        });
    }
}
