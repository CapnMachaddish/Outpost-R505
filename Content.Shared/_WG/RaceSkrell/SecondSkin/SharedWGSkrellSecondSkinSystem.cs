using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Player;

namespace Content.Shared._WG.RaceSkrell.SecondSkin;

/// <summary>Whoever wears a second skin can't be dragged by hand while they stand. Down or in cuffs they can.</summary>
public abstract partial class SharedWGSkrellSecondSkinSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] protected SharedPopupSystem Popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, PullAttemptEvent>(OnPullAttempt);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, BeingPulledAttemptEvent>(OnBeingPulledAttempt);
    }

    /// <summary>Whether a grip on this person slides off. It holds on anyone who is down, bound, stunned or asleep.</summary>
    public bool SlipsAway(EntityUid uid)
    {
        return HasComp<WGSkrellSecondSkinComponent>(uid) && _mobState.IsAlive(uid) && !_standing.IsDown(uid)
               && !HasComp<StunnedComponent>(uid) && !HasComp<KnockedDownComponent>(uid) && !HasComp<SleepingComponent>(uid)
               && (!TryComp<CuffableComponent>(uid, out var cuffs) || cuffs.CuffedHandCount == 0);
    }

    // A player gets to try, and learns why it fails.
    private void OnPullAttempt(Entity<WGSkrellSecondSkinComponent> ent, ref PullAttemptEvent args)
    {
        if (args.Cancelled || args.PulledUid != ent.Owner || !SlipsAway(ent))
            return;

        args.Cancelled = true;
        Popup.PopupClient(Loc.GetString("wg-second-skin-slips", ("wearer", Identity.Entity(ent, EntityManager))), ent, args.PullerUid);
    }

    // Everything else is told beforehand, so that it doesn't try for ever.
    private void OnBeingPulledAttempt(Entity<WGSkrellSecondSkinComponent> ent, ref BeingPulledAttemptEvent args)
    {
        if (!HasComp<ActorComponent>(args.Puller) && SlipsAway(ent))
            args.Cancel();
    }
}
