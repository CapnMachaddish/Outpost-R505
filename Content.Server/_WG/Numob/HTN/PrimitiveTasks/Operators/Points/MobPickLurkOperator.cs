using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find a position outside the target's sight.</summary>
[NumobRequires(typeof(MobLurkComponent))]
public sealed partial class MobPickLurkOperator : MobPointOperator
{
    [Dependency] private IRobustRandom _random = default!;
    private MobLurkSystem _lurk = default!;

    /// <summary>How far the mob moves, halved once if nothing is found that far.</summary>
    [DataField]
    public float Step;

    /// <summary>Headings in degrees, off straight away from the target, tried in order.</summary>
    [DataField]
    public List<float> Angles = new();

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _lurk = sysManager.GetEntitySystem<MobLurkSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Step <= 0f || !_lurk.TryGetTarget(owner, out var threat))
            return (false, null);

        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var own = TransformSystem.GetMapCoordinates(owner, xform);
        if (!Senses.CanSee(own, threat))
            return Target(xform.Coordinates);

        var away = own.Position - threat.Position;
        var distance = away.Length();
        var direction = distance > 0.01f ? away / distance : _random.NextAngle().ToVec();
        var sample = await SampleHeadings(owner, xform.Coordinates, own, direction, Angles, Step,
            point => !Senses.CanSee(point, threat), threat, distance, Pathfinding.GetFlags(blackboard), cancelToken);
        return (sample.Valid, sample.Effects);
    }
}
