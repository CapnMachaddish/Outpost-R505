using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.RaceSynth.Workshop;

/// <summary>What a full converter weighs, and no running while it prints. Shared so the client predicts the same speed.</summary>
public sealed class WGConverterSpeedSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGConverterBodyComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGConverterBodyComponent, WolfmedSpeedFloorEvent>(OnFinalSpeed, after: new[] { typeof(WGServoSurgeSpeedSystem) });
    }

    private void OnRefreshSpeed(Entity<WGConverterBodyComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Weight <= 0)
            return;

        var load = MathF.Max(0.1f, 1f - ent.Comp.Weight * ent.Comp.WeightSlow);
        args.ModifySpeed(load, load);
    }

    /// <summary>
    /// A printing Synth runs no faster than it walks. That is settled after every other modifier, as some clothes slow the walk
    /// alone.
    /// </summary>
    private void OnFinalSpeed(Entity<WGConverterBodyComponent> ent, ref WolfmedSpeedFloorEvent args)
    {
        if (ent.Comp.Printing && args.BaseSprint > 0f)
            args.Sprint = MathF.Min(args.Sprint, args.Walk * args.BaseWalk / args.BaseSprint);
    }
}
