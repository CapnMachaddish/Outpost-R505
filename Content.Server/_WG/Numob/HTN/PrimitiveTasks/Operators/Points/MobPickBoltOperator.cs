using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find an escape route away from known threats.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobPickBoltOperator : MobPointOperator
{
    [Dependency] private IRobustRandom _random = default!;
    private MobMoraleSystem _morale = default!;
    private MobWarySystem _wary = default!;

    /// <summary>One retry key for every bolt in the tree, so a failed search holds them all back.</summary>
    private static readonly object BoltRetryKey = new();

    protected override object RetryKey => BoltRetryKey;

    /// <summary>How far the mob runs, halved once if nothing is found that far.</summary>
    [DataField]
    public float Step;

    /// <summary>Headings in degrees, off straight away from the threat, tried in order.</summary>
    [DataField]
    public List<float> Angles = new() { 0, 40, -40, 80, -80 };

    /// <summary>Wait before the mob looks for a point again, with any bolt, after it finds none.</summary>
    [DataField]
    public TimeSpan FailCooldown;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _morale = sysManager.GetEntitySystem<MobMoraleSystem>();
        _wary = sysManager.GetEntitySystem<MobWarySystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var senses = EntManager.GetComponent<MobSensesComponent>(owner);
        if (Step <= 0f
            || !_wary.TryGetThreat(owner, out var threat)
            && !Senses.TryGetThreatPosition(owner, out threat)
            && !_morale.TryGetFleeFrom(owner, out threat))
            return (false, null);

        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var own = TransformSystem.GetMapCoordinates(owner, xform);
        if (threat.MapId != own.MapId)
            return (false, null);

        var away = own.Position - threat.Position;
        var distance = away.Length();
        var direction = distance > 0.01f ? away / distance : _random.NextAngle().ToVec();
        var spread = Vector2.Zero;
        foreach (var known in senses.Known)
        {
            var position = Ai.ToMap(known.Position);
            var off = own.Position - position.Position;
            var length = off.Length();
            if (position.MapId == own.MapId && length > 0.01f)
                spread += off / (length * length);
        }

        if (spread.LengthSquared() > 0.0001f)
        {
            var blended = direction + Vector2.Normalize(spread);
            if (blended.LengthSquared() > 0.0001f)
                direction = Vector2.Normalize(blended);
        }

        if (Senses.TryGetHerdCentre(owner, out var centre, out var cohesion))
        {
            var herdAway = centre - threat.Position;
            if (herdAway.Length() > 0.01f)
            {
                var blended = direction + herdAway.Normalized() * cohesion;
                if (blended.Length() > 0.01f)
                    direction = blended.Normalized();
            }
        }

        var sample = await SampleHeadings(owner, xform.Coordinates, own, direction, Angles, Step,
            point => Senses.CanSee(own, point), threat, distance, Pathfinding.GetFlags(blackboard), cancelToken);
        if (sample.Stopped)
            return (sample.Valid, sample.Effects);

        Ai.Log(owner, MobDecisionKind.NoBolt, threat, sample.Tried * 100 + sample.Pathed);
        HoldRetry(owner, FailCooldown);
        return (false, null);
    }
}
