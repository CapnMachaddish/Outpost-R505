using Content.Shared._ES.Weapons.Ranged.Attachments;
using Content.Shared._ES.Weapons.Ranged.Attachments.Components;
using Content.Shared.Actions;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._WG.ScopeToggle;

/// <summary>Gives whoever holds a scoped gun a button for its scope, and switches the scope off when they can't keep it up.</summary>
public sealed partial class WGScopeToggleSystem : EntitySystem
{
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContentEyeSystem _eye = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CursorOffsetRequiresWieldComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<WGScopeToggleComponent, WGToggleScopeActionEvent>(OnToggle);
        SubscribeLocalEvent<WGScopeToggleComponent, ItemUnwieldedEvent>(OnUnwielded);
        SubscribeLocalEvent<WGScopeToggleComponent, HandDeselectedEvent>(OnHandDeselected);

        SubscribeLocalEvent<WGScopedInComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WGScopedInComponent, KnockedDownEvent>(OnKnockedDown);
        SubscribeLocalEvent<WGScopedInComponent, PullStartedMessage>(OnPullStarted);

        // The attachments system adds or removes the optic's components on these events.
        SubscribeLocalEvent<ESGunAttachmentComponent, EntGotInsertedIntoContainerMessage>(OnAttached,
            after: [typeof(ESSharedGunAttachmentsSystem)]);
        SubscribeLocalEvent<ESGunAttachmentComponent, EntGotRemovedFromContainerMessage>(OnDetached,
            after: [typeof(ESSharedGunAttachmentsSystem)]);
    }

    private void OnGetActions(Entity<CursorOffsetRequiresWieldComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.InHands && EnsureToggleAction(ent) is { } action)
            args.AddAction(action);
    }

    private void OnToggle(Entity<WGScopeToggleComponent> ent, ref WGToggleScopeActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.On || CanScopeIn(ent, args.Performer))
            SetScope(ent, args.Performer, !ent.Comp.On);
    }

    private bool CanScopeIn(EntityUid gun, EntityUid user)
    {
        if (!TryComp<WieldableComponent>(gun, out var wieldable) || !wieldable.Wielded)
        {
            _popup.PopupClient(Loc.GetString("wieldable-component-requires", ("item", gun)), gun, user);
            return false;
        }

        if (_pulling.IsPulled(user))
        {
            _popup.PopupClient(Loc.GetString("wg-scope-toggle-pulled"), user, user);
            return false;
        }

        return true;
    }

    private void OnUnwielded(Entity<WGScopeToggleComponent> ent, ref ItemUnwieldedEvent args)
    {
        SetScope(ent, args.User, false);
    }

    private void OnHandDeselected(Entity<WGScopeToggleComponent> ent, ref HandDeselectedEvent args)
    {
        SetScope(ent, args.User, false);
    }

    private void OnStunned(Entity<WGScopedInComponent> ent, ref StunnedEvent args)
    {
        ScopeOut(ent);
    }

    private void OnKnockedDown(Entity<WGScopedInComponent> ent, ref KnockedDownEvent args)
    {
        ScopeOut(ent);
    }

    private void OnPullStarted(Entity<WGScopedInComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            ScopeOut(ent);
    }

    private void ScopeOut(Entity<WGScopedInComponent> user)
    {
        if (TryComp<WGScopeToggleComponent>(user.Comp.Gun, out var toggle))
            SetScope((user.Comp.Gun.Value, toggle), user, false);
    }

    private void SetScope(Entity<WGScopeToggleComponent> gun, EntityUid user, bool on)
    {
        if (gun.Comp.On == on || _timing.ApplyingState)
            return;

        gun.Comp.On = on;
        Dirty(gun);
        _actions.SetToggled(gun.Comp.ActionEntity, on);

        if (TerminatingOrDeleted(user))
            return;

        if (on)
        {
            var scopedIn = EnsureComp<WGScopedInComponent>(user);
            var otherGun = scopedIn.Gun;
            scopedIn.Gun = gun;
            Dirty(user, scopedIn);

            if (otherGun != gun.Owner && TryComp<WGScopeToggleComponent>(otherGun, out var otherToggle))
                SetScope((otherGun.Value, otherToggle), user, false);
        }
        else if (TryComp<WGScopedInComponent>(user, out var scopedIn) && scopedIn.Gun == gun.Owner)
        {
            RemCompDeferred<WGScopedInComponent>(user);
        }

        // Only the server has the scopes' PVS ranges.
        if (_net.IsServer)
            _eye.UpdatePvsScale(user);
    }

    private void OnAttached(Entity<ESGunAttachmentComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        var gun = args.Container.Owner;
        var holder = Transform(gun).ParentUid;
        if (_timing.ApplyingState || !HasComp<CursorOffsetRequiresWieldComponent>(gun) || !_hands.IsHolding(holder, gun))
            return;

        if (EnsureToggleAction(gun) is { } action)
            _actions.GrantActions(holder, new[] { action }, gun);
    }

    private void OnDetached(Entity<ESGunAttachmentComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        var gun = args.Container.Owner;
        if (_timing.ApplyingState || HasComp<CursorOffsetRequiresWieldComponent>(gun))
            return;

        if (!TryComp<WGScopeToggleComponent>(gun, out var toggle))
            return;

        SetScope((gun, toggle), Transform(gun).ParentUid, false);
        _actions.RemoveAction(toggle.ActionEntity);
    }

    /// <summary>Gets or makes a gun's toggle button. Null for anything but a gun.</summary>
    private EntityUid? EnsureToggleAction(EntityUid gun)
    {
        if (!HasComp<GunComponent>(gun) || TerminatingOrDeleted(gun))
            return null;

        var toggle = EnsureComp<WGScopeToggleComponent>(gun);
        if (!_actionContainer.EnsureAction(gun, ref toggle.ActionEntity, toggle.Action))
            return null;

        _actions.SetToggled(toggle.ActionEntity, toggle.On);
        Dirty(gun, toggle);
        return toggle.ActionEntity;
    }
}
