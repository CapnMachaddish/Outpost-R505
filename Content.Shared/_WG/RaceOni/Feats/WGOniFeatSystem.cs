using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Utility;

namespace Content.Shared._WG.RaceOni.Feats;

/// <summary>What being in a feat of strength keeps a body from doing. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGOniFeatSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniFeatComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGOniFeatComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGOniFeatComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGOniFeatComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<WGOniFeatComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGOniFeatComponent, ShotAttemptedEvent>(OnShot);
        SubscribeLocalEvent<WGOniFeatComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGOniFeatComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<WGOniFeatComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGOniFeatComponent, StartPullAttemptEvent>(OnPull);
        SubscribeLocalEvent<WGOniFeatComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGOniFeatComponent, InteractHandEvent>(OnTouched, before: new[] { typeof(InteractionPopupSystem) });
    }

    /// <summary>Puts a body into a feat. False if it is in one already.</summary>
    public bool TryBegin(EntityUid uid, bool rooted, EntityUid? partner = null, bool inviting = false, ResPath? sign = null, Color? color = null)
    {
        if (HasComp<WGOniFeatComponent>(uid))
            return false;

        // The rules read these as the component starts, so they are set first.
        AddComp(uid, new WGOniFeatComponent
        {
            Rooted = rooted,
            Partner = partner,
            Inviting = inviting,
            Sign = sign,
            SignColor = color ?? Color.White,
        });
        return true;
    }

    /// <summary>Takes a body out of whatever feat it is in.</summary>
    public void End(EntityUid uid)
    {
        RemComp<WGOniFeatComponent>(uid);
    }

    private void OnStartup(Entity<WGOniFeatComponent> ent, ref ComponentStartup args)
    {
        Changed(ent);
    }

    private void OnState(Entity<WGOniFeatComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Changed(ent);
    }

    private void Changed(Entity<WGOniFeatComponent> ent)
    {
        _blocker.UpdateCanMove(ent);
        var ev = new WGOniFeatChangedEvent(true);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnShutdown(Entity<WGOniFeatComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _blocker.UpdateCanMove(ent);
        var ev = new WGOniFeatChangedEvent(false);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnMove(Entity<WGOniFeatComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Rooted && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(Entity<WGOniFeatComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnShot(Entity<WGOniFeatComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnThrow(Entity<WGOniFeatComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnUse(Entity<WGOniFeatComponent> ent, ref UseAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnPickup(Entity<WGOniFeatComponent> ent, ref PickupAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnPull(Entity<WGOniFeatComponent> ent, ref StartPullAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>Asked about nothing in particular, the answer stays yes: that is how others tell who is awake and unbound.</summary>
    private void OnInteract(Entity<WGOniFeatComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && target != ent.Owner && target != ent.Comp.Partner)
            args.Cancelled = true;
    }

    /// <summary>Handled on both sides, so the client doesn't guess a hug.</summary>
    private void OnTouched(Entity<WGOniFeatComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Inviting)
            return;

        args.Handled = true;
        var ev = new WGOniFeatTouchedEvent(args.User);
        RaiseLocalEvent(ent, ref ev);
    }
}
