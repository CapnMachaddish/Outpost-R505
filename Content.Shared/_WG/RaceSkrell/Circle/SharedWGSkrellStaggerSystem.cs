using Content.Shared.Movement.Systems;
using Content.Shared.Rejuvenate;

namespace Content.Shared._WG.RaceSkrell.Circle;

/// <summary>Slows everyone in a circle for a moment when one of them is knocked out.</summary>
public abstract partial class SharedWGSkrellStaggerSystem : EntitySystem
{
    [Dependency] protected MovementSpeedModifierSystem Movement = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellStaggerComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGSkrellStaggerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSkrellStaggerComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnRefreshSpeed(Entity<WGSkrellStaggerComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.Speed, ent.Comp.Speed);
    }

    private void OnShutdown(Entity<WGSkrellStaggerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            Movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnRejuvenate(Entity<WGSkrellStaggerComponent> ent, ref RejuvenateEvent args)
    {
        RemCompDeferred<WGSkrellStaggerComponent>(ent);
    }
}
