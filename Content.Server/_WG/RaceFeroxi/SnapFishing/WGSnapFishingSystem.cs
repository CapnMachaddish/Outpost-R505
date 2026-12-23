using Content.Server._WG.Fishing;
using Content.Server.Actions;
using Content.Shared._WG.Fishing;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceFeroxi;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceFeroxi.SnapFishing;

/// <summary>
/// Fishing with the teeth: keep still in a world's open water, and snap in the moment a fish comes close. It gives the
/// plain fish of that water and none of what a rod can add, and one catch in a while.
/// </summary>
public sealed partial class WGSnapFishingSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private WGFeroxiBodySystem _body = default!;
    [Dependency] private WGFishingSystem _fishing = default!;
    [Dependency] private WGLiquidSystem _water = default!;

    /// <summary>When each player can catch the next one, so that another body doesn't get them a second fish.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _readyAt = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _readyAt.Clear());
        SubscribeLocalEvent<WGSnapFisherComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSnapFisherComponent, WGLiquidContactEvent>(OnContact);
        SubscribeLocalEvent<WGSnapFisherComponent, WGSnapFishActionEvent>(OnAction);
        SubscribeLocalEvent<WGSnapFisherComponent, MoveInputEvent>(OnMove);
        SubscribeLocalEvent<WGSnapFisherComponent, WolfmedBodyHitEvent>(OnHit);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSnapFisherComponent>();
        while (query.MoveNext(out var uid, out var fisher))
        {
            if (!fisher.Waiting || now < fisher.NextAt)
                continue;

            if (_body.MouthRefusal(uid) is { } refusal)
            {
                Stop((uid, fisher), refusal);
                continue;
            }

            if (fisher.Near)
            {
                Stop((uid, fisher), "wg-snap-fish-gone");
                continue;
            }

            fisher.Near = true;
            fisher.NextAt = now + fisher.Window;
            _audio.PlayPvs(fisher.SplashSound, uid);
            _body.Tell(uid, "wg-snap-fish-near", PopupType.LargeCaution);
        }
    }

    private void OnShutdown(Entity<WGSnapFisherComponent> ent, ref ComponentShutdown args)
    {
        _body.ShowAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action, false);
    }

    /// <summary>The action is only there while it is of use.</summary>
    private void OnContact(Entity<WGSnapFisherComponent> ent, ref WGLiquidContactEvent args)
    {
        var fishable = InFishingWater(ent);
        if (!fishable && ent.Comp.Waiting)
            Stop(ent, "wg-snap-fish-moved");

        _body.ShowAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action, fishable);
    }

    private void OnMove(Entity<WGSnapFisherComponent> ent, ref MoveInputEvent args)
    {
        if (ent.Comp.Waiting && args.HasDirectionalMovement)
            Stop(ent, "wg-snap-fish-moved");
    }

    private void OnHit(Entity<WGSnapFisherComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (ent.Comp.Waiting)
            Stop(ent, "wg-snap-fish-moved");
    }

    // The action is left unhandled: a handled one would clear the wait set in here.
    private void OnAction(Entity<WGSnapFisherComponent> ent, ref WGSnapFishActionEvent args)
    {
        if (ent.Comp.Waiting)
            TrySnap(ent);
        else
            TryWait(ent);
    }

    /// <summary>Goes still and waits for a fish, or says why not.</summary>
    public bool TryWait(Entity<WGSnapFisherComponent> ent)
    {
        if (ent.Comp.Waiting)
            return false;

        if (Refusal(ent) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        ent.Comp.Waiting = true;
        ent.Comp.Near = false;
        ent.Comp.NextAt = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(ent.Comp.MinWait, ent.Comp.MaxWait));
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _body.Tell(ent, "wg-snap-fish-wait");
        return true;
    }

    /// <summary>Snaps, whether or not a fish is there. True if one is caught.</summary>
    public bool TrySnap(Entity<WGSnapFisherComponent> ent)
    {
        if (!ent.Comp.Waiting)
            return false;

        if (_body.MouthRefusal(ent) is { } refusal)
        {
            Stop(ent, refusal);
            return false;
        }

        if (!TryComp<StaminaComponent>(ent, out var stamina) || WGSwimming.Reserve(stamina) < ent.Comp.StaminaCost)
        {
            Stop(ent, "wg-snap-fish-tired");
            return false;
        }

        // Never enough to stun a swimmer, whatever makes the effort dearer.
        _stamina.TakeStaminaDamage(ent, ent.Comp.StaminaCost, stamina, visual: false, damageLimit: stamina.CritThreshold - 0.1f);
        _audio.PlayPvs(ent.Comp.SnapSound, ent);
        if (!ent.Comp.Near)
        {
            Stop(ent, "wg-snap-fish-early");
            return false;
        }

        if (!InFishingWater(ent) || _fishing.PickTable(ent, false) is not { } id || !_prototypes.TryIndex<WGFishTablePrototype>(id, out var table)
            || table.Fish.Count == 0)
        {
            Stop(ent, "wg-snap-fish-nothing");
            return false;
        }

        Stop(ent, null);
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.CatchWait;
        if (TryComp<ActorComponent>(ent, out var actor))
            _readyAt[actor.PlayerSession.UserId] = ent.Comp.ReadyAt;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.CatchWait);

        var fish = SpawnAtPosition(_fishing.Pick(table.Fish), Transform(ent).Coordinates);
        _hands.PickupOrDrop(ent, fish);
        _audio.PlayPvs(ent.Comp.SplashSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-snap-fish-caught", ("fish", fish)), ent, ent, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-snap-fish-caught-others", ("user", Identity.Entity(ent, EntityManager)), ("fish", fish)),
            ent, Filter.PvsExcept(ent), true);
        return true;
    }

    private void Stop(Entity<WGSnapFisherComponent> ent, LocId? reason)
    {
        ent.Comp.Waiting = false;
        ent.Comp.Near = false;
        _actions.SetToggled(ent.Comp.ActionEntity, false);
        if (reason is { } text)
            _body.Tell(ent, text);
    }

    private LocId? Refusal(Entity<WGSnapFisherComponent> ent)
    {
        if (_body.MouthRefusal(ent) is { } refusal)
            return refusal;

        if (!InFishingWater(ent))
            return "wg-snap-fish-no-water";

        if (_timing.CurTime < ent.Comp.ReadyAt
            || TryComp<ActorComponent>(ent, out var actor) && _timing.CurTime < _readyAt.GetValueOrDefault(actor.PlayerSession.UserId))
            return "wg-snap-fish-too-soon";

        if (TryComp<InputMoverComponent>(ent, out var mover) && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None)
            return "wg-snap-fish-moved";

        if (!TryComp<StaminaComponent>(ent, out var stamina) || WGSwimming.Reserve(stamina) < ent.Comp.StaminaCost)
            return "wg-snap-fish-tired";

        if (!_hands.TryGetEmptyHand(ent, out _))
            return "wg-snap-fish-no-hand";

        if (_fishing.PickTable(ent, false) == null)
            return "wg-snap-fish-nothing";

        return null;
    }

    /// <summary>Whether the body stands or swims in a lake or sea of a world, at its surface.</summary>
    private bool InFishingWater(EntityUid uid)
    {
        return _water.Contact(uid) is { Infinite: true, Flood: false, Depth: > 0f } && _fishing.IsOpenWater(Transform(uid).Coordinates);
    }
}
