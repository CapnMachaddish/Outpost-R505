using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Interaction;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Target a hidden hostile with a grenade.</summary>
[NumobRequires]
public sealed partial class MobGrenadeOperator : MobOperator
{
    private const string GrenadeKey = "MobGrenade";
    private const string TargetKey = "MobGrenadeTarget";
    private const string TargetPositionKey = "MobGrenadeTargetPosition";
    private const string AtKey = "MobGrenadeAt";

    [Dependency] private IEntityManager _entManager = default!;
    private MobGrenadeSystem _grenades = default!;
    private RotateToFaceSystem _rotate = default!;
    private SharedTransformSystem _xform = default!;

    /// <summary>Blackboard key of a grenade an earlier task found to pick up. Unset, the mob throws one it carries.</summary>
    [DataField, NumobKey(false)]
    public string? ItemKey;

    /// <summary>Nobody the mob spares may stand within this of where it lands, nor may it.</summary>
    [DataField]
    public float BlastRadius = 4.5f;

    /// <summary>The farthest a hostile may be for it to throw at it.</summary>
    [DataField]
    public float MaxRange = 9f;

    /// <summary>The farthest it throws.</summary>
    [DataField]
    public float ThrowRange = 8f;

    /// <summary>The farthest from the hostile it may land.</summary>
    [DataField]
    public float LandNear = 3f;

    /// <summary>How long the hostile must have been out of its sight, in seconds.</summary>
    [DataField]
    public float MinUnseen = 3f;

    /// <summary>Seconds before anyone of the same group on the same grid throws again.</summary>
    [DataField]
    public float GroupCooldown = 20f;

    /// <summary>The least fuse, in seconds, left when it lands: a player's time to react to the shout.</summary>
    [DataField]
    public float MinFuse = 1.5f;

    private MobGrenadeRules Rules(EntityUid owner)
    {
        var tuning = _entManager.GetComponentOrNull<MobGrenadeComponent>(owner);
        return new MobGrenadeRules(BlastRadius, MaxRange, ThrowRange, LandNear,
            tuning?.MinUnseen ?? MinUnseen, tuning?.GroupCooldown ?? GroupCooldown, MinFuse);
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _grenades = sysManager.GetEntitySystem<MobGrenadeSystem>();
        _rotate = sysManager.GetEntitySystem<RotateToFaceSystem>();
        _xform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        EntityUid? item = null;
        if (ItemKey != null)
        {
            if (!blackboard.TryGetValue<EntityUid>(ItemKey, out var found, _entManager))
                return Task.FromResult<(bool, Dictionary<string, object>?)>((false, null));
            item = found;
        }

        if (!_grenades.TryPlan(owner, Rules(owner), out var grenade, out var target, out var at, grenadeItem: item))
            return Task.FromResult<(bool, Dictionary<string, object>?)>((false, null));

        return Task.FromResult<(bool, Dictionary<string, object>?)>((true, new Dictionary<string, object>
        {
            { GrenadeKey, grenade },
            { TargetKey, target.Uid },
            { TargetPositionKey, target.Position },
            { AtKey, at },
        }));
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(GrenadeKey, out var grenade, _entManager)
            || !blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !blackboard.TryGetValue<MapCoordinates>(TargetPositionKey, out var position, _entManager)
            || !blackboard.TryGetValue<EntityCoordinates>(AtKey, out var at, _entManager))
            return;

        _grenades.Ready(owner, grenade, target, at, Rules(owner), position);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobArmedGrenadeComponent>(owner, out var armed))
            return HTNOperatorStatus.Finished;

        _rotate.TryFaceCoordinates(owner, _xform.ToMapCoordinates(armed.At).Position);
        return _grenades.Tick(owner) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        _grenades.Release(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        blackboard.Remove<EntityUid>(GrenadeKey);
        blackboard.Remove<EntityUid>(TargetKey);
        blackboard.Remove<MapCoordinates>(TargetPositionKey);
        blackboard.Remove<EntityCoordinates>(AtKey);
    }
}
