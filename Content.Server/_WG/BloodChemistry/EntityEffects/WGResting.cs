using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.EntityEffects;
using Content.Shared.Standing;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry.EntityEffects;

/// <summary>
/// Passes while the target is asleep or, unless <see cref="Asleep"/> is set, lying down or buckled in.
/// </summary>
[UsedImplicitly]
public sealed partial class WGResting : EntityEffectCondition
{
    /// <summary>Whether only sleep counts.</summary>
    [DataField]
    public bool Asleep;

    public override bool Condition(EntityEffectBaseArgs args)
    {
        var entities = args.EntityManager;
        var uid = args.TargetEntity;
        if (entities.HasComponent<SleepingComponent>(uid))
            return true;

        if (Asleep)
            return false;

        return (entities.TryGetComponent(uid, out BuckleComponent? buckle) && buckle.Buckled)
               || entities.System<StandingStateSystem>().IsDown(uid);
    }

    public override string GuidebookExplanation(IPrototypeManager prototype)
    {
        return Loc.GetString("wg-blood-meal-condition-resting", ("asleep", Asleep));
    }
}
