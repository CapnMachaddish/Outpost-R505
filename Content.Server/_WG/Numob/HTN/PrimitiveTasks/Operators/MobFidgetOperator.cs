using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Buckle;
using Content.Shared.NPC.Systems;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Waits out an idle time. While it waits the mob turns now and then: to its idle spot, to an ally beside it or to
/// a random side. A herd member stops waiting when enough of its herd moves off. The mob leaves its idle spot when
/// the wait ends for any reason.
/// </summary>
[NumobRequires]
public sealed partial class MobFidgetOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    private EntityLookupSystem _lookup = default!;
    private MobSensesSystem _senses = default!;
    private MobSpotSystem _spots = default!;
    private NpcFactionSystem _faction = default!;
    private SharedBuckleSystem _buckle = default!;
    private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<NumobComponent>> _near = new();

    /// <summary>Blackboard key of the time to wait, in seconds.</summary>
    [DataField(required: true)]
    public string Key = string.Empty;

    /// <summary>Blackboard key of the time to the next turn.</summary>
    [DataField]
    public string TurnKey = "FidgetTime";

    /// <summary>Shortest time between two turns, in seconds.</summary>
    [DataField]
    public float GapMin = 4f;

    /// <summary>Longest time between two turns, in seconds.</summary>
    [DataField]
    public float GapMax = 10f;

    /// <summary>How close an ally must be for the mob to turn to it.</summary>
    [DataField]
    public float AllyRange = 3f;

    /// <summary>Chance a mob at its idle spot turns to face it.</summary>
    [DataField]
    public float TurnChance = 0.6f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _lookup = sysManager.GetEntitySystem<EntityLookupSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _spots = sysManager.GetEntitySystem<MobSpotSystem>();
        _faction = sysManager.GetEntitySystem<NpcFactionSystem>();
        _buckle = sysManager.GetEntitySystem<SharedBuckleSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        if (!blackboard.TryGetValue<float>(Key, out var timer, _entManager))
            return HTNOperatorStatus.Finished;

        timer -= frameTime;
        blackboard.SetValue(Key, timer);
        if (timer <= 0f)
            return HTNOperatorStatus.Finished;

        var gap = blackboard.GetValueOrDefault<float>(TurnKey, _entManager) - frameTime;
        if (gap > 0f)
        {
            blackboard.SetValue(TurnKey, gap);
            return HTNOperatorStatus.Continuing;
        }

        blackboard.SetValue(TurnKey, _random.NextFloat(GapMin, GapMax));
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_entManager.TryGetComponent<MobHerdComponent>(owner, out var herd)
            && _senses.TryGetHerdHeading(owner, out _, out var moving)
            && moving >= herd.FollowShare)
            return HTNOperatorStatus.Finished;

        if (!_buckle.IsBuckled(owner))
            Turn(owner);

        return HTNOperatorStatus.Continuing;
    }

    private void Turn(EntityUid owner)
    {
        var own = _transform.GetMapCoordinates(owner);
        var atSpot = _spots.TryGetSpot(owner, out var spot) && _entManager.EntityExists(spot);
        if (atSpot && _random.Prob(TurnChance))
        {
            Face(owner, own.Position, _transform.GetMapCoordinates(spot).Position);
            return;
        }

        _near.Clear();
        _lookup.GetEntitiesInRange(own, AllyRange, _near);
        foreach (var other in _near)
        {
            if (other.Owner == owner || !_senses.IsFighting(other) || !_faction.IsEntityFriendly(owner, other.Owner))
                continue;

            Face(owner, own.Position, _transform.GetMapCoordinates(other).Position);
            return;
        }

        if (!atSpot)
            _transform.SetWorldRotation(owner, _random.NextAngle());
    }

    private void Face(EntityUid owner, System.Numerics.Vector2 from, System.Numerics.Vector2 to)
    {
        var delta = to - from;
        if (delta.LengthSquared() > 0.01f)
            _transform.SetWorldRotation(owner, delta.ToWorldAngle());
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);

        _spots.Leave(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        blackboard.Remove<float>(TurnKey);
        // A better plan may want the rest of the wait, so it only goes when the wait ended by itself.
        if (status != HTNOperatorStatus.BetterPlan)
            blackboard.Remove<float>(Key);
    }
}
