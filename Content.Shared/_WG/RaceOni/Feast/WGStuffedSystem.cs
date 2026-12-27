using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.RaceOni.Feast;

/// <summary>The slow walk of someone who ate for two.</summary>
public sealed partial class WGStuffedSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStuffedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGStuffedComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGStuffedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGStuffedComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
    }

    private void OnStartup(Entity<WGStuffedComponent> ent, ref ComponentStartup args)
    {
        _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnState(Entity<WGStuffedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnShutdown(Entity<WGStuffedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnSpeed(Entity<WGStuffedComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.Speed);
    }
}
