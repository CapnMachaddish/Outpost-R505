using System.Linq;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceArachnid.SpareLegs;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceArachnid.SpareLegs;

/// <summary>
/// Getting up on the back limbs with both walking legs gone, and coming down again. It ends by itself as soon as
/// anything puts the body on the floor, or a walking leg works again.
/// </summary>
public sealed partial class WGSpareLegsSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private BodyPartFunctionalitySystem _functionality = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGSilkSystem _silk = default!;
    [Dependency] private WolfmedConsciousnessSystem _consciousness = default!;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.5);

    private readonly List<(EntityUid Uid, string Reason)> _ended = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSpareLegsComponent, WolfmedConsciousnessChangedEvent>(OnConsciousness);
        SubscribeLocalEvent<WGSpareLegsComponent, WGSpareLegsEvent>(OnAction);
        SubscribeLocalEvent<WGSpareLegsComponent, WGSpareLegsDoAfterEvent>(OnRisen);
        SubscribeLocalEvent<WGSpareLegsComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Lost legs always show up as a cause or a blocker of being down, and so do legs that are back.</summary>
    private void OnConsciousness(Entity<WGSpareLegsComponent> ent, ref WolfmedConsciousnessChangedEvent args)
    {
        RefreshAction(ent);
    }

    private void OnShutdown(Entity<WGSpareLegsComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // The action goes last, as coming down brings it back.
        if (HasComp<WGOnSpareLegsComponent>(ent))
            End(ent, "wg-spare-legs-down");
        HideAction(ent);
    }

    private void RefreshAction(Entity<WGSpareLegsComponent> ent)
    {
        if (!_consciousness.WgLegsGone(ent))
            HideAction(ent);
        else if (ent.Comp.ActionEntity == null)
            _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void HideAction(Entity<WGSpareLegsComponent> ent)
    {
        if (ent.Comp.ActionEntity is not { } action)
            return;

        ent.Comp.ActionEntity = null;
        _actions.RemoveAction(ent.Owner, action);
    }

    #region Getting up

    private void OnAction(Entity<WGSpareLegsComponent> ent, ref WGSpareLegsEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGOnSpareLegsComponent>(ent))
            End(ent, "wg-spare-legs-down");
        else
            TryRise(ent);
    }

    /// <summary>Starts to get up, or tells the Arachnid why it can't.</summary>
    public bool TryRise(Entity<WGSpareLegsComponent> ent)
    {
        if (!CanRise(ent) || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.RiseTime, new WGSpareLegsDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false, // being down makes everything else take longer
            }))
            return false;

        _silk.Tell(ent, "wg-spare-legs-start");
        return true;
    }

    private bool CanRise(Entity<WGSpareLegsComponent> ent)
    {
        if (!_silk.CanAct(ent, standing: false))
            return false;

        var refusal = !_consciousness.WgLegsGone(ent) || HasComp<LegsParalyzedComponent>(ent) ? "wg-spare-legs-not-needed"
            : HeldDown(ent) ? "wg-spare-legs-held"
            : IsHurtOtherwise(ent) ? "wg-spare-legs-hurt"
            : _hands.EnumerateHeld(ent).Count() > 1 ? "wg-spare-legs-hands"
            : null;
        if (refusal == null)
            return true;

        _silk.Tell(ent, refusal);
        return false;
    }

    private bool HeldDown(EntityUid uid)
    {
        return HasComp<KnockedDownComponent>(uid) || HasComp<StunnedComponent>(uid) || _containers.IsEntityInContainer(uid)
               || TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled;
    }

    /// <summary>Whether pain, blood loss or anything else but the legs keeps a body down.</summary>
    private bool IsHurtOtherwise(EntityUid uid)
    {
        return TryComp<WolfmedConsciousnessComponent>(uid, out var state)
               && state.State != WolfmedConsciousness.Up
               && (state.Cause != WolfmedCause.Legs || (state.Blockers & ~WolfmedCauseFlags.Legs) != WolfmedCauseFlags.None);
    }

    private void OnRisen(Entity<WGSpareLegsComponent> ent, ref WGSpareLegsDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (HasComp<WGOnSpareLegsComponent>(ent) || !CanRise(ent))
            return;

        EnsureComp<WGOnSpareLegsComponent>(ent).NextCheck = _timing.CurTime + CheckEvery;

        // The lost legs no longer hold it down, which stands it up. A body whose state isn't kept there is stood up here.
        _consciousness.Refresh(ent);
        _standing.Stand(ent);
        if (_standing.IsDown(ent))
        {
            End(ent, "wg-spare-legs-fell");
            return;
        }

        _movement.RefreshMovementSpeedModifiers(ent);
        _alerts.ShowAlert(ent, ent.Comp.Alert);
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _silk.Tell(ent, "wg-spare-legs-up");
    }

    #endregion

    #region Coming down

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _ended.Clear();
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGOnSpareLegsComponent>();
        while (query.MoveNext(out var uid, out var legs))
        {
            if (_standing.IsDown(uid) || !_mobState.IsAlive(uid))
            {
                _ended.Add((uid, "wg-spare-legs-fell"));
                continue;
            }

            if (now < legs.NextCheck)
                continue;

            legs.NextCheck = now + CheckEvery;
            _functionality.Refresh(uid); // the end of an EMP on a cybernetic leg doesn't do it
            if (_consciousness.WgLegsGone(uid))
                DropExtra(uid);
            else
                _ended.Add((uid, "wg-spare-legs-healed"));
        }

        foreach (var (uid, reason) in _ended)
        {
            End(uid, reason);
        }
    }

    /// <summary>Whatever else ended up in its hands, handed over or grabbed, is let go.</summary>
    private void DropExtra(EntityUid uid)
    {
        var held = _hands.EnumerateHeld(uid).ToArray();
        if (held.Length < 2)
            return;

        var keep = _hands.GetActiveItem(uid) ?? held[0];
        foreach (var item in held)
        {
            if (item != keep)
                _hands.TryDrop(uid, item, checkActionBlocker: false);
        }

        _silk.Tell(uid, "wg-spare-legs-one-hand");
    }

    /// <summary>
    /// Takes a body off its back limbs. With a leg that works it goes on on that, at that leg's own speed. Without one it
    /// is on the floor again.
    /// </summary>
    public void End(EntityUid uid, string message)
    {
        if (!RemComp<WGOnSpareLegsComponent>(uid) || TerminatingOrDeleted(uid))
            return;

        if (TryComp<WGSpareLegsComponent>(uid, out var spare))
        {
            _alerts.ClearAlert(uid, spare.Alert);
            _actions.SetToggled(spare.ActionEntity, false);
            RefreshAction((uid, spare));
        }

        _silk.Tell(uid, message);
        if (_consciousness.WgLegsGone(uid))
        {
            _standing.Down(uid);
            _consciousness.Refresh(uid);
        }

        _movement.RefreshMovementSpeedModifiers(uid);
    }

    #endregion
}
