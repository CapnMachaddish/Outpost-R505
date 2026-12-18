using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Reads the downed foe a merciful mob means to disarm or cuff and the cuffs for it, or with <see cref="Stash"/>
/// the armoury it brings taken weapons to.
/// </summary>
[NumobRequires(typeof(MobMercyComponent))]
public sealed partial class MobFindMercyOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobItemUseSystem _items = default!;
    private MobMercySystem _mercy = default!;

    /// <summary>Picks the armoury instead of a foe.</summary>
    [DataField]
    public bool Stash;

    /// <summary>Blackboard key the cuffs are written to.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key the place to take the cuffs from is written to.</summary>
    [DataField]
    public string CoordinatesKey = NumobBlackboard.ItemCoordinates;

    /// <summary>Blackboard key the foe or the armoury is written to.</summary>
    [DataField]
    public string TargetKey = "MercyTarget";

    /// <summary>Blackboard key its place is written to.</summary>
    [DataField]
    public string TargetCoordinatesKey = "MercyCoordinates";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _mercy = sysManager.GetEntitySystem<MobMercySystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (blackboard.TryGetValue<EntityUid>(TargetKey, out var foe, _entManager))
            _mercy.NoteSeek(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), foe);
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Stash)
        {
            if (!_mercy.TryGetArmoury(owner, out var point, out var at))
                return InvalidPlan;

            return Plan(true, new Dictionary<string, object>
            {
                { TargetKey, point },
                { TargetCoordinatesKey, at },
            });
        }

        if (!_mercy.TryGetSubdue(owner, out var foe, out var cuffs))
            return InvalidPlan;

        var effects = new Dictionary<string, object>
        {
            { TargetKey, foe },
            { TargetCoordinatesKey, _entManager.GetComponent<TransformComponent>(foe).Coordinates },
        };

        if (cuffs is { } item)
        {
            effects[Key] = item;
            effects[CoordinatesKey] = _items.TakeSpot(item);
            effects[NumobBlackboard.TakeRange] = _items.TakeRange(item);
        }

        return Plan(true, effects);
    }
}
