using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.SharedGourd;

/// <summary>Tells a body that sake from a gourd is in its blood. Only an Oni's body does anything with it.</summary>
public sealed partial class WGGourdSakeEffect : EntityEffect
{
    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return Loc.GetString("wg-oni-sake-guidebook");
    }

    public override void Effect(EntityEffectBaseArgs args)
    {
        var ev = new WGGourdSakeEvent();
        args.EntityManager.EventBus.RaiseLocalEvent(args.TargetEntity, ref ev);
    }
}
