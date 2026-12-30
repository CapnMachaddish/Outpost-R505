using Content.Shared.Carrying;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.BioAugments;

/// <summary>Predict muscle, adrenaline and late rejection effects on movement.</summary>
public sealed class WGBioMovementSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBioStatusComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
    }

    private void OnSpeed(Entity<WGBioStatusComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var factor = ent.Comp.Weak ? 0.8f : 1f;
        if (HasComp<CarryingSlowdownComponent>(ent))
            factor *= 1f + ent.Comp.Muscle * 0.09f;
        else if (CompOrNull<PullerComponent>(ent)?.Pulling != null)
            factor *= 1f + ent.Comp.Muscle * 0.017f;

        var burst = ent.Comp.Surge * 0.1f;
        if (TryComp<WGChimeraMoltComponent>(ent, out var hunt))
            burst = Math.Max(burst, 0.15f + 0.1f * hunt.Stage);
        args.ModifySpeed(factor, factor * (1f + ent.Comp.Muscle * 0.05f + burst));
    }
}
