using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Events;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;

namespace Content.Shared._WG.RaceDiona;

/// <summary>
/// Keeps a rooted Diona from walking off, sitting down elsewhere or climbing by itself. What others do to it is never
/// blocked.
/// </summary>
public sealed partial class WGRootedMovementSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRootedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGRootedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGRootedComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<WGRootedComponent, BuckleAttemptEvent>(OnBuckle);
        SubscribeLocalEvent<WGRootedComponent, SelfBeforeClimbEvent>(OnClimb);
        SubscribeLocalEvent<WGRootedComponent, AttemptMobCollideEvent>(OnMobCollide);
    }

    private void OnStartup(Entity<WGRootedComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGRootedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnCanMove(Entity<WGRootedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnBuckle(Entity<WGRootedComponent> ent, ref BuckleAttemptEvent args)
    {
        if (args.User != ent.Owner)
            return;

        args.Cancelled = true;
        if (args.Popup)
            _popup.PopupClient(Loc.GetString("wg-diona-root-held"), ent, ent);
    }

    private void OnClimb(Entity<WGRootedComponent> ent, ref SelfBeforeClimbEvent args)
    {
        if (args.PuttingOnTable != ent.Owner)
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("wg-diona-root-held"), ent, ent);
    }

    /// <summary>People who walk past don't nudge it off its spot.</summary>
    private void OnMobCollide(Entity<WGRootedComponent> ent, ref AttemptMobCollideEvent args)
    {
        args.Cancelled = true;
    }
}
