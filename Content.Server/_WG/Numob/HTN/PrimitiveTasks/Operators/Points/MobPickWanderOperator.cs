using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

// TODO: incomplete, see the Todo section in Docs/_WG/Numob/README.md.
/// <summary>Choose a route within the leash, considering direction and herd movement.</summary>
[NumobRequires]
public sealed partial class MobPickWanderOperator : MobPointOperator, IMobStroll
{
    [Dependency] private IRobustRandom _random = default!;
    private MobEvaGearSystem _gear = default!;

    /// <summary>How many random paths to try.</summary>
    [DataField]
    public int Samples;

    /// <summary>Path search limit.</summary>
    [DataField]
    public int Limit;

    /// <summary>Path search limit when the mob roams.</summary>
    [DataField]
    public int RoamLimit;

    /// <summary>Chance that the mob roams, using <see cref="RoamLimit"/>.</summary>
    [DataField]
    public float RoamChance;

    /// <summary>How much the mob favours its last heading.</summary>
    [DataField]
    public float HeadingWeight;

    /// <summary>Blackboard key of the heading a wander keeps, in the frame of the grid the mob stands on.</summary>
    [DataField]
    public string HeadingKey = "WanderHeading";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _gear = sysManager.GetEntitySystem<MobEvaGearSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var own = TransformSystem.GetMapCoordinates(owner, xform);

        if (!Ai.IsInsideLeash(owner, xform.GridUid, own))
            return await GoHome(owner, blackboard, cancelToken);

        // Weightless with no magboots, a stroll is a crawl on the pack that never arrives.
        if (EntManager.TryGetComponent<MobEvaGearComponent>(owner, out var gear)
            && _gear.Floats((owner, gear), xform))
            return (false, null);

        var limit = _random.Prob(RoamChance) ? RoamLimit : Limit;
        var heading = blackboard.TryGetValue<Vector2>(HeadingKey, out var last, EntManager)
            ? Ai.ToWorldDirection(xform.Coordinates, last)
            : Vector2.Zero;
        var candidates = new List<(float Score, PathResultEvent Path, EntityCoordinates Target, Vector2 Direction)>();
        var herded = Senses.TryGetHerdCentre(owner, out var centre, out var cohesion);

        for (var i = 0; i < Samples; i++)
        {
            var sample = await RandomPathEnd(owner, limit, Pathfinding.GetFlags(blackboard) & ~PathFlags.Interact,
                cancelToken);
            if (sample is not { } found)
                continue;

            var (path, end, endMap, _) = found;
            var delta = endMap.Position - own.Position;
            var distance = delta.Length();
            if (distance <= 0.01f)
                continue;

            var direction = delta / distance;
            var score = distance * (1f + HeadingWeight * Vector2.Dot(direction, heading));
            if (herded)
                score -= cohesion * (endMap.Position - centre).Length();

            candidates.Add((score, path, end, direction));
        }

        if (candidates.Count == 0)
            return (false, null);

        candidates.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        var pick = candidates[_random.Next(Math.Max(1, candidates.Count / 4))];
        return (true, new Dictionary<string, object>
        {
            { TargetKey, pick.Target },
            { PathfindKey, pick.Path },
            { HeadingKey, Ai.AnchorDirection(xform.Coordinates, pick.Direction) },
        });
    }
}
