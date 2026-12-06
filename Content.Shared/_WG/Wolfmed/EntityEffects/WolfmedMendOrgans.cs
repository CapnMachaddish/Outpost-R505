using Content.Shared._Onyx.Wounds;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Wolfmed.EntityEffects;

/// <summary>
/// Restores health to every damaged flesh organ of a wound host that still works, except the brain. A failed organ,
/// a cybernetic one and a chassis's are left to surgery and parts.
/// </summary>
public sealed partial class WolfmedMendOrgans : EntityEffect
{
    /// <summary>Health restored to each organ per metabolism tick, before reagent scaling.</summary>
    [DataField] public FixedPoint2 Amount = 0.15;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("reagent-effect-guidebook-mend-organs", ("chance", Probability), ("amount", Amount.Float()));

    public override void Effect(EntityEffectBaseArgs args)
    {
        if (!args.EntityManager.HasComponent<WoundHostComponent>(args.TargetEntity))
            return;

        var scale = args is EntityEffectReagentArgs reagent ? reagent.Scale : FixedPoint2.New(1);
        var mend = new WolfmedMendOrgansEvent(Amount * scale);
        args.EntityManager.EventBus.RaiseLocalEvent(args.TargetEntity, ref mend);
    }
}

/// <summary>Raised on a wound host to restore this much health to each of its mendable organs.</summary>
[ByRefEvent]
public readonly record struct WolfmedMendOrgansEvent(FixedPoint2 Amount);
