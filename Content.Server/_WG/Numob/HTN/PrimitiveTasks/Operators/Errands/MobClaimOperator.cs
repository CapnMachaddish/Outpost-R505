using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Acquire a target at startup and release that same target on plan shutdown.</summary>
public abstract partial class MobReservationOperator : MobOperator
{
    [Dependency] protected IEntityManager EntManager = default!;
    protected MobErrandSystem Errands = default!;
    protected abstract string TargetKey { get; }
    protected virtual bool Reserve => true;
    protected virtual TimeSpan? Duration => null;

    /// <summary>What the claim is for, so readers such as a medic's care check can tell it apart.</summary>
    protected virtual MobClaimPurpose Purpose => MobClaimPurpose.None;

    /// <summary>The priority the claim holds at: a higher claim by another mob takes it over.</summary>
    protected virtual int ClaimPriority => 0;

    private string _claimedKey = string.Empty;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        Errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _claimedKey = $"{TargetKey}Claimed";
    }

    protected virtual bool NeedsClaim(EntityUid owner, EntityUid target) => true;

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!Reserve || !blackboard.TryGetValue<EntityUid>(TargetKey, out var target, EntManager))
            return;

        if (!NeedsClaim(owner, target))
            blackboard.SetValue(_claimedKey, EntityUid.Invalid);
        else if (Errands.TryClaim(owner, target, Purpose, ClaimPriority, Duration))
            blackboard.SetValue(_claimedKey, target);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        return !Reserve || blackboard.TryGetValue<EntityUid>(_claimedKey, out var target, EntManager)
            && (target == EntityUid.Invalid || Errands.Owns(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), target, Purpose, 0))
            ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        if (Reserve && blackboard.TryGetValue<EntityUid>(_claimedKey, out var target, EntManager) && target != EntityUid.Invalid)
            Errands.Release(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), target, 0);

        blackboard.Remove<EntityUid>(_claimedKey);
    }
}

/// <summary>Reserve a target until the plan ends.</summary>
[NumobRequires]
public sealed partial class MobClaimOperator : MobReservationOperator
{
    protected override string TargetKey => Key;
    protected override TimeSpan? Duration => ClaimTime;

    /// <summary>Blackboard key of the thing to claim.</summary>
    [DataField]
    public string Key = NumobBlackboard.Target;

    /// <summary>The longest the claim lasts, should the plan never end.</summary>
    [DataField]
    public TimeSpan ClaimTime = TimeSpan.FromMinutes(3);

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var valid = blackboard.TryGetValue<EntityUid>(Key, out var target, EntManager)
                    && !Errands.ClaimedByOther(owner, target);
        return Task.FromResult<(bool, Dictionary<string, object>?)>((valid, null));
    }
}
