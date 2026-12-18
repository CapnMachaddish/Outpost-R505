using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Picks an ally that is down or dead and the item that treats it.</summary>
[NumobRequires(typeof(MobAidComponent))]
public sealed partial class MobFindAidOperator : MobOperator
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
    public string PatientKey = "Patient";

    /// <summary>Blackboard key the ally's place is written to.</summary>
    [DataField]
    public string PatientCoordinatesKey = "PatientCoordinates";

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
        if (blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager))
            _items.NoteSeek(owner, item);

        if (blackboard.TryGetValue<EntityUid>(PatientKey, out var patient, _entManager)
            && _entManager.EntityExists(patient))
        {
            _ai.Log(owner, MobDecisionKind.Aid, _transform.GetMapCoordinates(patient));
            _aid.NoteSeek(owner, patient);
        }
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        // A walk that failed on the way counts against the ally, so one no path reaches is given up on, not retried
        // every plan. A treatment that failed is counted by the treatment.
        if (WalkFailed(blackboard, _entManager)
            && blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var owner, _entManager)
            && blackboard.TryGetValue<EntityUid>(PatientKey, out var patient, _entManager))
            _aid.Miss(owner, patient);

        base.PlanShutdown(blackboard);
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_aid.TryFindAid(owner, out var patient, out var item))
            return InvalidPlan;

        return Plan(true, new Dictionary<string, object>
        {
            { Key, item },
            { CoordinatesKey, _items.TakeSpot(item) },
            { NumobBlackboard.TakeRange, _items.TakeRange(item) },
            { PatientKey, patient },
            // On the grid, not the bed or carrier the patient may be parented to.
            { PatientCoordinatesKey, _transform.GetMoverCoordinates(patient) },
        });
    }
}
