using System.Linq;
using Content.Server._WG.Fire;
using Content.Server.Chat.Systems;
using Content.Server.Pointing.EntitySystems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Server._WG.RaceDiona;

/// <summary>What a lent arm does on whoever wears it, and what is done to it.</summary>
public sealed partial class WGLendArmSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PointingSystem _pointing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;

    /// <summary>How far an arm looks for someone to point at, in tiles.</summary>
    private const float PointRange = 6f;

    /// <summary>What a second of fire costs the arm on top of its share, for each point of the fire's weight.</summary>
    private const float ExtraBurn = 0.5f;

    private void InitializeTricks()
    {
        SubscribeLocalEvent<WGArmLenderComponent, WGLentArmActionEvent>(OnTrick);
        SubscribeLocalEvent<WGArmWearerComponent, DamageChangedEvent>(OnWearerDamaged);
        SubscribeLocalEvent<WGArmWearerComponent, WGFireDamageEvent>(OnWearerBurning);
        SubscribeLocalEvent<WGArmWearerComponent, ReactionEntityEvent>(OnWearerSplashed);
    }

    private void OnTrick(Entity<WGArmLenderComponent> ent, ref WGLentArmActionEvent args)
    {
        if (args.Handled || ent.Comp.Lent is not { } arm || !TryComp<WGLentArmComponent>(arm, out var lent))
            return;

        args.Handled = true;
        TryTrick(ent, (arm, lent), args.Gesture);
    }

    /// <summary>Has a lent arm do something, or tells its Diona why it won't. Every trick shares one wait.</summary>
    public bool TryTrick(Entity<WGArmLenderComponent> ent, Entity<WGLentArmComponent> arm, WGArmGesture gesture)
    {
        if (WhyNotTrick(ent, arm, gesture) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var wearer = arm.Comp.Wearer!.Value;
        switch (gesture)
        {
            case WGArmGesture.Wave:
                Say(wearer, Loc.GetString("wg-diona-arm-does-wave"));
                break;
            case WGArmGesture.ThumbsUp:
                Say(wearer, Loc.GetString("wg-diona-arm-does-thumbs-up"));
                break;
            case WGArmGesture.Point:
                var at = FindSomeone(wearer) ?? wearer;
                _pointing.WgArrow(wearer, at);
                Say(wearer, Loc.GetString("wg-diona-arm-does-point", ("target", at == wearer ? Loc.GetString("wg-diona-arm-its-wearer") : Identity.Name(at, EntityManager))));
                break;
            case WGArmGesture.Tap:
                _audio.PlayPvs(ent.Comp.TapSound, wearer);
                Say(wearer, Loc.GetString("wg-diona-arm-does-tap"));
                _popup.PopupEntity(Loc.GetString("wg-diona-arm-tapped"), wearer, wearer, PopupType.Medium);
                break;
            case WGArmGesture.Hold:
                Hold(ent, arm, wearer);
                break;
            case WGArmGesture.LetGo:
                if (HandOf(arm, wearer) is { } hand && _hands.TryDrop(wearer, hand, checkActionBlocker: false))
                    Say(wearer, Loc.GetString("wg-diona-arm-does-let-go"));
                else
                    Say(wearer, Loc.GetString("wg-diona-arm-does-nothing"));
                break;
        }

        foreach (var action in ent.Comp.ActionEntities)
        {
            _actions.SetCooldown(action, ent.Comp.Cooldown);
        }

        _adminLog.Add(LogType.Action, gesture is WGArmGesture.Hold or WGArmGesture.LetGo ? LogImpact.Medium : LogImpact.Low,
            $"{ToPrettyString(ent):player} had its lent arm {gesture} on {ToPrettyString(wearer):target}");
        return true;
    }

    private string? WhyNotTrick(Entity<WGArmLenderComponent> ent, Entity<WGLentArmComponent> arm, WGArmGesture gesture)
    {
        if (arm.Comp.Wearer is not { } wearer || TerminatingOrDeleted(wearer) || _mobState.IsDead(wearer))
            return "wg-diona-arm-refuse-gone";

        if (!_mobState.IsAlive(ent))
            return "wg-diona-refuse-out";

        if (!IsNear(ent, wearer))
            return "wg-diona-arm-refuse-far";

        if (_timing.CurTime < arm.Comp.BehavesUntil)
            return "wg-diona-arm-refuse-slapped";

        return gesture is WGArmGesture.Hold or WGArmGesture.LetGo
               && TryComp<WGArmWearerComponent>(wearer, out var worn) && worn.LastHurt != TimeSpan.MinValue
               && _timing.CurTime < worn.LastHurt + ent.Comp.HurtWait
            ? "wg-diona-arm-refuse-fight"
            : null;
    }

    /// <summary>Whether two bodies are on the same ship or on the same world.</summary>
    private bool IsNear(EntityUid lender, EntityUid wearer)
    {
        var here = Transform(lender);
        var there = Transform(wearer);
        return here.GridUid != null && here.GridUid == there.GridUid
               || here.MapUid is { } map && there.MapUid is { } other && _dormancy.PlanetOf(map) is { } world && world == _dormancy.PlanetOf(other);
    }

    /// <summary>Everyone near reads that the arm did it, not its wearer.</summary>
    private void Say(EntityUid wearer, string what)
    {
        _chat.TrySendInGameICMessage(wearer, what, InGameICChatType.Emote, ChatTransmitRange.Normal,
            nameOverride: Loc.GetString("wg-diona-arm-name", ("user", Identity.Name(wearer, EntityManager))), ignoreActionBlocker: true);
    }

    private EntityUid? FindSomeone(EntityUid wearer)
    {
        var here = Transform(wearer).Coordinates;
        return _lookup.GetEntitiesInRange<MobStateComponent>(here, PointRange)
            .Where(mob => mob.Owner != wearer && !_containers.IsEntityInContainer(mob) && _interaction.InRangeUnobstructed(wearer, mob.Owner, PointRange))
            .OrderBy(mob => here.TryDistance(EntityManager, Transform(mob).Coordinates, out var distance) ? distance : PointRange)
            .Select(mob => (EntityUid?) mob.Owner)
            .FirstOrDefault();
    }

    /// <summary>The hand at the end of a lent arm.</summary>
    private Hand? HandOf(EntityUid arm, EntityUid wearer)
    {
        if (!TryComp<HandsComponent>(wearer, out var hands))
            return null;

        foreach (var (part, comp) in _parts.GetBodyPartChildren(arm))
        {
            if (comp.PartType == BodyPartType.Hand && _parts.GetParentPartAndSlotOrNull(part) is { } place
                && _hands.TryGetHand(wearer, SharedBodySystem.GetPartSlotContainerId(place.Slot), out var hand, hands))
                return hand;
        }

        return null;
    }

    private void Hold(Entity<WGArmLenderComponent> ent, Entity<WGLentArmComponent> arm, EntityUid wearer)
    {
        if (HandOf(arm, wearer)?.HeldEntity is not { } held || HasComp<UnremoveableComponent>(held) || HasComp<VirtualItemComponent>(held))
        {
            Say(wearer, Loc.GetString("wg-diona-arm-does-nothing"));
            return;
        }

        // A thing that is pulled away all the same is no worse for it.
        var stuck = EnsureComp<UnremoveableComponent>(held);
        stuck.DeleteOnDrop = false;
        arm.Comp.Held = held;
        arm.Comp.HoldsUntil = _timing.CurTime + ent.Comp.HoldTime;
        Say(wearer, Loc.GetString("wg-diona-arm-does-hold", ("item", held)));
    }

    private void Release(Entity<WGLentArmComponent> arm)
    {
        if (arm.Comp.Held is { } held && !TerminatingOrDeleted(held))
            RemComp<UnremoveableComponent>(held);

        arm.Comp.Held = null;
    }

    /// <summary>The wearer slaps the arm, which behaves for a while.</summary>
    private void Slap(Entity<WGArmWearerComponent> ent)
    {
        if (!TryComp<WGLentArmComponent>(ent.Comp.Arm, out var arm) || !TryComp<WGArmLenderComponent>(arm.Lender, out var lender))
            return;

        Release((ent.Comp.Arm, arm));
        arm.BehavesUntil = _timing.CurTime + lender.SlapTime;
        _audio.PlayPvs(lender.TapSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-slap", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-slapped"), arm.Lender, arm.Lender, PopupType.MediumCaution);
    }

    private void OnWearerDamaged(Entity<WGArmWearerComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } delta || DamageSpecifier.GetPositive(delta).GetTotal() < 1)
            return;

        ent.Comp.LastHurt = _timing.CurTime;
        // Nor does it go on holding what someone needs in a fight.
        if (TryComp<WGLentArmComponent>(ent.Comp.Arm, out var arm))
            Release((ent.Comp.Arm, arm));
    }

    /// <summary>Wood burns twice: once with the body it is on, and once more by itself.</summary>
    private void OnWearerBurning(Entity<WGArmWearerComponent> ent, ref WGFireDamageEvent args)
    {
        if (TerminatingOrDeleted(ent.Comp.Arm))
            return;

        var burn = new DamageSpecifier();
        burn.DamageDict["Heat"] = FixedPoint2.New(args.Weight * ExtraBurn);
        _routing.TryApplyPartDamage(ent, ent.Comp.Arm, burn);
    }

    private void OnWearerSplashed(Entity<WGArmWearerComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || !TryComp<WGLentArmComponent>(ent.Comp.Arm, out var arm)
            || !TryComp<WGArmLenderComponent>(arm.Lender, out var lender) || !lender.WeedKillers.Contains(args.Reagent.ID))
            return;

        // Next look, so nothing comes off in the middle of a splash.
        arm.Loose = true;
    }
}
