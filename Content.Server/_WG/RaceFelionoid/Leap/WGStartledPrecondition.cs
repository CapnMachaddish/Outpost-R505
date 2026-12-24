using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Content.Shared._WG.RaceFelionoid.Leap;
using Robust.Shared.Map;

namespace Content.Server._WG.RaceFelionoid.Leap;

/// <summary>
/// Whether something is near enough to startle a shy animal. A cat that crouches and creeps has to come much closer than
/// anyone else, or there would be no stalking it.
/// </summary>
[NumobRequires]
public sealed partial class WGStartledPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private SharedTransformSystem _transform = default!;

    [DataField(required: true)]
    public string TargetKey = default!;

    [DataField(required: true)]
    public string RangeKey = default!;

    /// <summary>How close a crouching cat gets, in tiles. Less than it can leap.</summary>
    [DataField]
    public float StalkedRange = 2.5f;

    /// <inheritdoc/>
    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    /// <inheritdoc/>
    public override bool IsMet(NPCBlackboard blackboard)
    {
        if (!blackboard.TryGetValue<EntityCoordinates>(NPCBlackboard.OwnerCoordinates, out var here, _entManager)
            || !blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !_entManager.TryGetComponent<TransformComponent>(target, out var xform))
            return false;

        var range = blackboard.GetValueOrDefault<float>(RangeKey, _entManager);
        if (_entManager.HasComponent<WGStalkingComponent>(target))
            range = MathF.Min(range, StalkedRange);

        return _transform.InRange(here, xform.Coordinates, range);
    }
}
