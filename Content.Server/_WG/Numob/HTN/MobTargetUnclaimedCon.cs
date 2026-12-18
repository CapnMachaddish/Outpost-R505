namespace Content.Server._WG.Numob.HTN;

/// <summary>
/// 1 unless another mob has claimed the target or it is being left alone (<see cref="MobErrandSystem.Free"/>). A
/// <c>MobClaimOperator</c> after the pick claims it.
/// </summary>
public sealed partial class MobTargetUnclaimedCon : MobUtilityConsideration
{
    public override float GetScore(IEntityManager entMan, EntityUid owner, EntityUid target)
    {
        return entMan.System<MobErrandSystem>().Free(owner, target) ? 1f : 0f;
    }
}
