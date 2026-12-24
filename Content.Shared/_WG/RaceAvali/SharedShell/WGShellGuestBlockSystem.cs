using Content.Shared.ActionBlocker;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.RaceAvali.SharedShell;

/// <summary>Keeps a shell's guest from doing anything but leaving; on both sides, so the client predicts it.</summary>
public sealed partial class WGShellGuestBlockSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShellGuestComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGShellGuestComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGShellGuestComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<WGShellGuestComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<WGShellGuestComponent, ShotAttemptedEvent>(OnShotAttempt);
        SubscribeLocalEvent<WGShellGuestComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShellGuestComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShellGuestComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShellGuestComponent, DropAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShellGuestComponent, ThrowAttemptEvent>(OnAttempt);
    }

    private void OnStartup(Entity<WGShellGuestComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGShellGuestComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnUpdateCanMove(Entity<WGShellGuestComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnInteractionAttempt(Entity<WGShellGuestComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnShotAttempt(Entity<WGShellGuestComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnAttempt(Entity<WGShellGuestComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGShellGuestComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGShellGuestComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGShellGuestComponent> ent, ref DropAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGShellGuestComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();
}
