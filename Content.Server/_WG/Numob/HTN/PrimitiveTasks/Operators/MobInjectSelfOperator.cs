using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Chemistry.Components;
using Content.Server.Chemistry.EntitySystems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Use the selected hypospray on yourself.</summary>
[NumobRequires]
public sealed partial class MobInjectSelfOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private HypospraySystem _hypospray = default!;
    private MobItemUseSystem _items = default!;
    private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>Blackboard key of the hypospray.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>The share of a full dose that must reach the blood for the injection to count.</summary>
    [DataField]
    public float MinDoseFraction = 0.5f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _hypospray = sysManager.GetEntitySystem<HypospraySystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _solutions = sysManager.GetEntitySystem<SharedSolutionContainerSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            || !_entManager.TryGetComponent<HyposprayComponent>(item, out var hypospray))
            return HTNOperatorStatus.Failed;

        // The inject call also answers true when nothing went in (an empty pen, blood that takes no more), and a dose
        // can leave the pen without reaching the blood, so success is read from the blood.
        var dose = FixedPoint2.Min(hypospray.TransferAmount, Volume(item, hypospray)).Float();
        var before = Blood(owner);
        if (dose > 0f
            && _hypospray.TryDoInject((item, hypospray), owner, owner)
            && Blood(owner) - before >= dose * MinDoseFraction)
        {
            _items.Treated(owner);
            return HTNOperatorStatus.Finished;
        }

        _items.Reject(owner, item);
        return HTNOperatorStatus.Failed;
    }

    private float Blood(EntityUid owner)
    {
        return _solutions.TryGetInjectableSolution(owner, out _, out var solution) ? solution.Volume.Float() : 0f;
    }

    private FixedPoint2 Volume(EntityUid item, HyposprayComponent hypospray)
    {
        return _solutions.TryGetSolution(item, hypospray.SolutionName, out _, out var solution)
            ? solution.Volume
            : FixedPoint2.Zero;
    }
}
