using Content.Server.Actions;
using Content.Shared._WG.RaceFeroxi;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceFeroxi.ShedTooth;

/// <summary>Works a loose tooth out of a shark's mouth. The bite is weaker for a while, and the next tooth takes time to come loose.</summary>
public sealed partial class WGShedToothSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGFeroxiBodySystem _body = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShedToothComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGShedToothComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGShedToothComponent, WGShedToothActionEvent>(OnAction);
        SubscribeLocalEvent<WGShedToothComponent, WGShedToothDoAfterEvent>(OnShed);
        SubscribeLocalEvent<WGShedToothComponent, GetMeleeDamageEvent>(OnBite);
    }

    private void OnMapInit(Entity<WGShedToothComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGShedToothComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGShedToothComponent> ent, ref WGShedToothActionEvent args)
    {
        TryShed(ent);
    }

    /// <summary>Starts working a tooth out, or says why not.</summary>
    public bool TryShed(Entity<WGShedToothComponent> ent)
    {
        if (Refusal(ent) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.WorkTime, new WGShedToothDoAfterEvent(), ent)
        {
            BreakOnDamage = true,
            NeedHand = true,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _body.Tell(ent, "wg-shed-tooth-start");
        return true;
    }

    private void OnShed(Entity<WGShedToothComponent> ent, ref WGShedToothDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (Refusal(ent) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return;
        }

        var now = _timing.CurTime;
        ent.Comp.ReadyAt = now + ent.Comp.Wait;
        ent.Comp.SoreUntil = now + ent.Comp.SoreTime;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Wait);

        var tooth = SpawnAtPosition(ent.Comp.Tooth, Transform(ent).Coordinates);
        if (TryComp<WGFeroxiToothComponent>(tooth, out var comp))
        {
            comp.Donor = ent;
            comp.DonorUser = UserOf(ent);
        }

        _hands.PickupOrDrop(ent, tooth);
        _body.Tell(ent, "wg-shed-tooth-done");
    }

    private void OnBite(Entity<WGShedToothComponent> ent, ref GetMeleeDamageEvent args)
    {
        if (args.User == ent.Owner && args.Weapon == ent.Owner && _timing.CurTime < ent.Comp.SoreUntil)
            args.Damage *= ent.Comp.SoreShare;
    }

    private LocId? Refusal(Entity<WGShedToothComponent> ent)
    {
        if (_body.MouthRefusal(ent) is { } refusal)
            return refusal;

        if (_timing.CurTime < ent.Comp.ReadyAt)
            return "wg-shed-tooth-too-soon";

        return null;
    }

    /// <summary>The player in a body, or null if nobody plays it.</summary>
    public NetUserId? UserOf(EntityUid uid)
    {
        return CompOrNull<ActorComponent>(uid)?.PlayerSession.UserId;
    }
}
