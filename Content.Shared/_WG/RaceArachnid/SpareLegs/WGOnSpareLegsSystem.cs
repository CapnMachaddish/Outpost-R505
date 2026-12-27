using System.Linq;
using Content.Shared._WG.RMCCore.Slow;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceArachnid.SpareLegs;

/// <summary>What going on the back limbs costs: one slow speed, one item, and no two-handed weapon.</summary>
public sealed partial class WGOnSpareLegsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan PopupEvery = TimeSpan.FromSeconds(2);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOnSpareLegsComponent, WolfmedSpeedFloorEvent>(OnSpeed);
        SubscribeLocalEvent<WGOnSpareLegsComponent, ModifySlowOnDamageSpeedEvent>(OnDamageSlowdown);
        SubscribeLocalEvent<WGOnSpareLegsComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGOnSpareLegsComponent, ShotAttemptedEvent>(OnShot);
        SubscribeLocalEvent<WieldableComponent, WieldAttemptEvent>(OnWield);
    }

    /// <summary>Walking and running come to the same.</summary>
    private void OnSpeed(Entity<WGOnSpareLegsComponent> ent, ref WolfmedSpeedFloorEvent args)
    {
        if (args.BaseWalk <= 0f || args.BaseSprint <= 0f)
            return;

        var rooted = TryComp<RMCRootedComponent>(ent, out var root) && root.Running;
        var share = rooted ? 0f : MathF.Max(ent.Comp.SpeedShare * args.SprintSlowdown, ent.Comp.SlowestShare);
        var speed = MovementSpeedModifierComponent.DefaultBaseSprintSpeed * share;
        args.Walk = speed / args.BaseWalk;
        args.Sprint = speed / args.BaseSprint;
    }

    /// <summary>
    /// A body is slowed by all its damage together. Here the damage of the legs it no longer walks on is left out. Their
    /// wounds' own slowdown is left out by FractureEffectSystem.
    /// </summary>
    private void OnDamageSlowdown(Entity<WGOnSpareLegsComponent> ent, ref ModifySlowOnDamageSpeedEvent args)
    {
        if (!TryComp<DamageableComponent>(ent, out var damage) || !TryComp<SlowOnDamageComponent>(ent, out var slow))
            return;

        var legs = new HashSet<EntityUid>();
        foreach (var (leg, _) in _body.WgCarriers(ent.Owner))
        {
            foreach (var (part, _) in _body.GetBodyPartChildren(leg))
            {
                legs.Add(part);
            }
        }

        var rest = damage.TotalDamage;
        foreach (var part in legs)
        {
            if (TryComp<DamageableComponent>(part, out var hurt))
                rest -= hurt.TotalDamage;
        }

        var reached = FixedPoint2.Zero;
        var speed = 1f;
        foreach (var (threshold, modifier) in slow.SpeedModifierThresholds)
        {
            if (rest < threshold || threshold <= reached)
                continue;

            reached = threshold;
            speed = modifier;
        }

        args.Speed = MathF.Max(args.Speed, speed);
    }

    /// <summary>One hand holds something, and the other holds the body steady.</summary>
    private void OnPickup(EntityUid uid, WGOnSpareLegsComponent component, PickupAttemptEvent args)
    {
        if (HasComp<MultiHandedItemComponent>(args.Item) || _hands.EnumerateHeld(uid).Any())
            args.Cancel();
    }

    private void OnShot(Entity<WGOnSpareLegsComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!HasComp<WieldableComponent>(args.Used.Owner))
            return;

        args.Cancel();
        Explain(ent);
    }

    private void OnWield(Entity<WieldableComponent> ent, ref WieldAttemptEvent args)
    {
        if (!TryComp<WGOnSpareLegsComponent>(args.User, out var legs))
            return;

        args.Cancel();
        Explain((args.User, legs));
    }

    private void Explain(Entity<WGOnSpareLegsComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextPopup)
            return;

        ent.Comp.NextPopup = _timing.CurTime + PopupEvery;
        _popup.PopupClient(Loc.GetString("wg-spare-legs-one-hand"), ent, ent);
    }
}
