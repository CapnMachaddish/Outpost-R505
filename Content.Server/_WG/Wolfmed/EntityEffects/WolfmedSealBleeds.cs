using Content.Server._WG.Wolfmed.Life;
using Content.Shared._Onyx.Wounds;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfmed.EntityEffects;

/// <summary>Slowly closes a wound host's bleeds, cut arteries included. Internal bleeds and a chassis's leaks are left alone.</summary>
public sealed partial class WolfmedSealBleeds : EntityEffect
{
    /// <summary>Taken off the body's bleed rate per metabolism tick, before reagent scaling. Tranexamic acid takes 1.5.</summary>
    [DataField]
    public float Rate = 0.1f;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("reagent-effect-guidebook-seal-bleeds", ("chance", Probability));

    public override void Effect(EntityEffectBaseArgs args)
    {
        if (!args.EntityManager.HasComponent<WoundHostComponent>(args.TargetEntity) ||
            args.EntityManager.System<WolfmedShutdownSystem>().IsMechanical(args.TargetEntity))
            return;

        var scale = args is EntityEffectReagentArgs reagent ? reagent.Scale : FixedPoint2.New(1);
        args.EntityManager.System<WoundBleedingSystem>()
            .SealBleeds(args.TargetEntity, Rate * scale.Float());
    }
}
