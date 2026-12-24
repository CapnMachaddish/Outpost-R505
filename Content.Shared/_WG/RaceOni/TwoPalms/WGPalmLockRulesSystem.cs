using Content.Shared.ActionBlocker;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Throwing;

namespace Content.Shared._WG.RaceOni.TwoPalms;

/// <summary>What two people with a blade between them can't do. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGPalmLockRulesSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPalmLockComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPalmLockComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPalmLockComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<WGPalmLockComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGPalmLockComponent, ChangeDirectionAttemptEvent>(OnTurn);
        SubscribeLocalEvent<WGPalmLockComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGPalmLockComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<WGPalmLockComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGPalmLockComponent, DropAttemptEvent>(OnDrop);
        SubscribeLocalEvent<WGPalmLockComponent, ThrowAttemptEvent>(OnThrow);
    }

    private void OnStartup(Entity<WGPalmLockComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGPalmLockComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnMove(Entity<WGPalmLockComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnInteract(Entity<WGPalmLockComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnTurn(Entity<WGPalmLockComponent> ent, ref ChangeDirectionAttemptEvent args) => args.Cancel();

    private void OnAttack(Entity<WGPalmLockComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnUse(Entity<WGPalmLockComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnPickup(Entity<WGPalmLockComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    private void OnDrop(Entity<WGPalmLockComponent> ent, ref DropAttemptEvent args) => args.Cancel();

    private void OnThrow(Entity<WGPalmLockComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();
}
