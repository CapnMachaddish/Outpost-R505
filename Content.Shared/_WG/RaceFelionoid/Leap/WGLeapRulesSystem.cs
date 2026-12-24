using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.RaceFelionoid.Leap;

/// <summary>What a stalking cat, a cat that holds someone down and whoever it holds can't do meanwhile. Predicted.</summary>
public sealed partial class WGLeapRulesSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStalkingComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);

        // Where mobs push each other about, a push must not carry a leap off its line or a cat off its prey.
        SubscribeLocalEvent<WGLeapingComponent, AttemptMobCollideEvent>(OnLeapingPushed);
        SubscribeLocalEvent<WGLeapingComponent, AttemptMobTargetCollideEvent>(OnLeapingPushes);
        SubscribeLocalEvent<WGPinningComponent, AttemptMobCollideEvent>(OnPinningPushed);
        SubscribeLocalEvent<WGPinningComponent, AttemptMobTargetCollideEvent>(OnPinningPushes);

        SubscribeLocalEvent<WGPinnedComponent, UpdateCanMoveEvent>(OnPinnedMove);
        SubscribeLocalEvent<WGPinnedComponent, AttackAttemptEvent>(OnPinnedAttack);
        SubscribeLocalEvent<WGPinnedComponent, AfterAutoHandleStateEvent>(OnPinnedState);
        SubscribeLocalEvent<WGPinnedComponent, ComponentShutdown>(OnPinnedShutdown);

        SubscribeLocalEvent<WGPinningComponent, AttackAttemptEvent>(OnPinningAttack);
        SubscribeLocalEvent<WGPinningComponent, InteractionAttemptEvent>(OnPinningInteract);
        SubscribeLocalEvent<WGPinningComponent, UseAttemptEvent>(OnPinningUse);
        SubscribeLocalEvent<WGPinningComponent, PickupAttemptEvent>(OnPinningPickup);
    }

    private void OnSpeed(Entity<WGStalkingComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.Speed, ent.Comp.Speed);
    }

    private void OnLeapingPushed(Entity<WGLeapingComponent> ent, ref AttemptMobCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnLeapingPushes(Entity<WGLeapingComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnPinningPushed(Entity<WGPinningComponent> ent, ref AttemptMobCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnPinningPushes(Entity<WGPinningComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnPinnedMove(Entity<WGPinnedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Held && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnPinnedAttack(Entity<WGPinnedComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp.Held)
            args.Cancel();
    }

    private void OnPinnedState(Entity<WGPinnedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnPinnedShutdown(Entity<WGPinnedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnPinningAttack(Entity<WGPinningComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp.HandsFull)
            args.Cancel();
    }

    private void OnPinningInteract(Entity<WGPinningComponent> ent, ref InteractionAttemptEvent args)
    {
        if (ent.Comp.HandsFull)
            args.Cancelled = true;
    }

    private void OnPinningUse(Entity<WGPinningComponent> ent, ref UseAttemptEvent args)
    {
        if (ent.Comp.HandsFull)
            args.Cancel();
    }

    private void OnPinningPickup(Entity<WGPinningComponent> ent, ref PickupAttemptEvent args)
    {
        if (ent.Comp.HandsFull)
            args.Cancel();
    }
}
