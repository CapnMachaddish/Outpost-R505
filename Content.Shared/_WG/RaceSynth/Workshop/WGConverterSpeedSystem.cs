using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.RaceSynth.Workshop;

/// <summary>What a full converter weighs, and no running while it prints. Shared so the client predicts the same speed.</summary>
public sealed class WGConverterSpeedSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGConverterBodyComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnRefreshSpeed(Entity<WGConverterBodyComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Weight > 0)
        {
            var load = MathF.Max(0.1f, 1f - ent.Comp.Weight * ent.Comp.WeightSlow);
            args.ModifySpeed(load, load);
        }

        if (ent.Comp.Printing && TryComp(ent, out MovementSpeedModifierComponent? speed) &&
            speed.BaseSprintSpeed > speed.BaseWalkSpeed)
            args.ModifySpeed(1f, speed.BaseWalkSpeed / speed.BaseSprintSpeed);
    }
}
