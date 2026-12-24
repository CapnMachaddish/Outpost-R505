using Content.Server._WG.PlayerAsk;
using Content.Server.Actions;
using Content.Server.Carrying;
using Content.Shared._WG.CombatFacing;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Tripod;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.Actions.Events;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Gravity;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.Tripod;

/// <summary>
/// Planting your feet with a long gun, and lending your shoulder to one friend's. Both bodies are checked every tick, each
/// for itself, so neither is left rooted when the other is gone.
/// </summary>
public sealed partial class WGTripodSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCombatFacingSystem _facing = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGTripodRulesSystem _rules = default!;

    /// <summary>How far a planted body can be nudged before it loses its footing, in tiles.</summary>
    private const float Footing = 0.4f;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/people-group.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTripodComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTripodComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGTripodComponent, WGTripodActionEvent>(OnAction);
        SubscribeLocalEvent<WGTripodComponent, WGPlantDoAfterEvent>(OnPlantDone);
        SubscribeLocalEvent<WGTripodComponent, WGUnplantDoAfterEvent>(OnUnplantDone);
        SubscribeLocalEvent<WGTripodComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGTripodComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGTripodComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGPlantedComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGPlantedComponent, CMDisarmEvent>(OnTackled);
        SubscribeLocalEvent<WGPlantedComponent, WGMeleeLandedEvent>(OnBlow);
        SubscribeLocalEvent<WGPlantedComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<WGPlantedComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPlantedComponent, WGPlantedChangedEvent>(OnPlantedChanged);
        SubscribeLocalEvent<WGRestedGunComponent, GetVerbsEvent<Verb>>(OnRestedVerbs);
        SubscribeLocalEvent<WGRestedGunComponent, WGGunLiftedEvent>(OnLifted);
    }

    private void OnMapInit(Entity<WGTripodComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGTripodComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        if (!TerminatingOrDeleted(ent))
            RemComp<WGPlantedComponent>(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var planted = EntityQueryEnumerator<WGPlantedComponent>();
        while (planted.MoveNext(out var uid, out var comp))
        {
            if (!CanStay(uid, comp))
                Unplant(uid);
            else if (!HasComp<MouseRotatorComponent>(uid))
                _combat.WgSetFaceCursor(uid, true); // leaving combat mode took it away
        }

        var rested = EntityQueryEnumerator<WGRestedGunComponent>();
        while (rested.MoveNext(out var uid, out var comp))
        {
            if (!CanRest(uid, comp.Mount))
                LiftGun(uid);
        }
    }

    #region Planting

    private void OnAction(Entity<WGTripodComponent> ent, ref WGTripodActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = HasComp<WGPlantedComponent>(ent) ? TryStandUp(ent) : TryPlant(ent);
    }

    /// <summary>Begins to plant their feet, or says why not.</summary>
    public bool TryPlant(Entity<WGTripodComponent> ent)
    {
        if (Refusal(ent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.PlantTime, new WGPlantDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        });
    }

    private void OnPlantDone(Entity<WGTripodComponent> ent, ref WGPlantDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        Plant(ent);
    }

    /// <summary>Plants their feet at once, if they still can.</summary>
    public bool Plant(Entity<WGTripodComponent> ent)
    {
        if (HasComp<WGPlantedComponent>(ent) || Refusal(ent) != null)
            return false;

        _melee.LowerGuard(ent);
        // The rules read these as the component starts, so they are set first.
        var planted = new WGPlantedComponent
        {
            Spread = ent.Comp.Spread,
            FireArc = ent.Comp.FireArc,
            TurnSpeed = ent.Comp.TurnSpeed,
            Spot = _transform.GetMoverCoordinates(ent),
        };
        AddComp(ent, planted);
        _combat.WgSetFaceCursor(ent, true);
        _popup.PopupEntity(Loc.GetString("wg-oni-tripod-planted", ("user", Identity.Entity(ent, EntityManager))), ent);
        return true;
    }

    private string? Refusal(Entity<WGTripodComponent> ent)
    {
        if (!_strength.CanKeep(ent))
            return "wg-oni-refuse-out";

        if (_timing.CurTime < ent.Comp.Ready)
            return "wg-oni-tripod-wait";

        if (_rules.LongGun(ent) == null)
            return "wg-oni-tripod-no-gun";

        if (IsUnsteady(ent) || HasComp<WGRestedGunComponent>(ent))
            return "wg-oni-tripod-unsteady";

        return null;
    }

    /// <summary>Whether something carries, holds or drags a body, or there is nothing under it to stand on.</summary>
    private bool IsUnsteady(EntityUid uid)
    {
        return _gravity.IsWeightless(uid) || _containers.IsEntityInContainer(uid)
               || TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled
               || TryComp<PullableComponent>(uid, out var pullable) && pullable.Puller != null
               || HasComp<BeingCarriedComponent>(uid) || HasComp<CarryingComponent>(uid);
    }

    private bool CanStay(EntityUid uid, WGPlantedComponent comp)
    {
        if (!_strength.CanKeep(uid) || _rules.LongGun(uid) == null || IsUnsteady(uid) || !comp.Spot.IsValid(EntityManager))
            return false;

        var here = _transform.GetMapCoordinates(uid);
        var spot = _transform.ToMapCoordinates(comp.Spot);
        return here.MapId == spot.MapId && (here.Position - spot.Position).Length() <= Footing;
    }

    /// <summary>Begins to get up. Being knocked out of it is faster.</summary>
    public bool TryStandUp(Entity<WGTripodComponent> ent)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.StandTime, new WGUnplantDoAfterEvent(), ent)
        {
            NeedHand = false,
            MultiplyDelay = false,
            RequireCanInteract = false,
        });
    }

    private void OnUnplantDone(Entity<WGTripodComponent> ent, ref WGUnplantDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        Unplant(ent);
    }

    /// <summary>Ends it, for the friend on the shoulder too.</summary>
    public void Unplant(EntityUid uid)
    {
        RemComp<WGPlantedComponent>(uid);
    }

    private void OnPlantedChanged(Entity<WGPlantedComponent> ent, ref WGPlantedChangedEvent args)
    {
        if (args.Planted)
            return;

        if (ent.Comp.Friend is { } friend && !TerminatingOrDeleted(friend) && CompOrNull<WGRestedGunComponent>(friend)?.Mount == ent.Owner)
            RemComp<WGRestedGunComponent>(friend);

        if (TerminatingOrDeleted(ent))
            return;

        // A fresh one turns freely again, and is gone if they had no use for it before.
        _combat.WgSetFaceCursor(ent, false);
        if (_combat.IsInCombatMode(ent) && _facing.WantsFaceCursor(ent))
            _combat.WgSetFaceCursor(ent, true);
    }

    /// <summary>A shove counts when it is tried: a mount can't be braced against it.</summary>
    private void OnShoved(Entity<WGPlantedComponent> ent, ref DisarmAttemptEvent args)
    {
        KnockOut(ent);
    }

    /// <summary>A xeno's tackle takes the place of a shove and never gets as far as one.</summary>
    private void OnTackled(Entity<WGPlantedComponent> ent, ref CMDisarmEvent args)
    {
        KnockOut(ent);
    }

    private void OnBlow(Entity<WGPlantedComponent> ent, ref WGMeleeLandedEvent args)
    {
        if (args.Heavy)
            KnockOut(ent);
    }

    /// <summary>Breaks someone's stance, and keeps them from taking it again for a while.</summary>
    private void KnockOut(Entity<WGPlantedComponent> ent)
    {
        if (TryComp<WGTripodComponent>(ent, out var tripod))
        {
            tripod.Ready = _timing.CurTime + tripod.Cooldown;
            _actions.SetCooldown(tripod.ActionEntity, tripod.Cooldown);
        }

        Unplant(ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-tripod-broken", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.MediumCaution);
    }

    private void OnDetached(Entity<WGPlantedComponent> ent, ref PlayerDetachedEvent args)
    {
        Unplant(ent);
    }

    private void OnExamined(Entity<WGPlantedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-oni-tripod-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    private void OnRejuvenate(Entity<WGTripodComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Ready = TimeSpan.Zero;
        _actions.ClearCooldown(ent.Comp.ActionEntity);
    }

    #endregion

    #region A friend's gun

    private void OnGetVerbs(Entity<WGTripodComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == ent.Owner
            || !TryComp<WGPlantedComponent>(ent, out var planted) || planted.Friend != null || _rules.LongGun(args.Target) == null)
            return;

        var friend = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryOffer(ent, friend),
            Text = Loc.GetString("wg-oni-tripod-verb"),
            Message = Loc.GetString("wg-oni-tripod-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Asks someone beside a planted body whether they want its shoulder.</summary>
    public bool TryOffer(Entity<WGTripodComponent> ent, EntityUid friend)
    {
        if (!TryComp<WGPlantedComponent>(ent, out var planted) || planted.Friend != null || !CanRest(friend, ent)
            || !_ask.TryAsk(ent, friend, ent.Comp.Offer, ent.Comp.OfferTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-tripod-no-offer"), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-oni-tripod-offered"), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-tripod-offer", ("user", Identity.Entity(ent, EntityManager))), ent, friend);
        return true;
    }

    private void OnAccepted(Entity<WGTripodComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert == ent.Comp.Offer)
            TryRest(ent, args.Asked);
    }

    /// <summary>Lays a friend's gun across a planted shoulder.</summary>
    public bool TryRest(Entity<WGTripodComponent> ent, EntityUid friend)
    {
        if (!TryComp<WGPlantedComponent>(ent, out var planted) || planted.Friend != null || HasComp<WGRestedGunComponent>(friend)
            || !CanRest(friend, ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-tripod-cannot"), friend, friend);
            return false;
        }

        planted.Friend = friend;
        AddComp(friend, new WGRestedGunComponent { Kick = ent.Comp.FriendKick, Mount = ent });
        _popup.PopupEntity(Loc.GetString("wg-oni-tripod-rested", ("user", Identity.Entity(ent, EntityManager))), friend, friend);
        return true;
    }

    /// <summary>Whether someone can rest, or keep resting, a long gun on this body.</summary>
    private bool CanRest(EntityUid friend, EntityUid mount)
    {
        return friend != mount && !TerminatingOrDeleted(mount) && HasComp<WGPlantedComponent>(mount) && !HasComp<WGPlantedComponent>(friend)
               && TryComp<WGTripodComponent>(mount, out var tripod) && _strength.CanKeep(friend) && !IsUnsteady(friend)
               && _rules.LongGun(friend) != null && _interaction.InRangeUnobstructed(friend, mount, tripod.FriendRange);
    }

    private void OnRestedVerbs(Entity<WGRestedGunComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner)
            return;

        args.Verbs.Add(new Verb
        {
            Act = () => LiftGun(ent),
            Text = Loc.GetString("wg-oni-tripod-verb-lift"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Takes a gun off the shoulder it rests on.</summary>
    public void LiftGun(EntityUid friend)
    {
        RemComp<WGRestedGunComponent>(friend);
    }

    private void OnLifted(Entity<WGRestedGunComponent> ent, ref WGGunLiftedEvent args)
    {
        if (TryComp<WGPlantedComponent>(ent.Comp.Mount, out var planted) && planted.Friend == ent.Owner)
            planted.Friend = null;

        if (!TerminatingOrDeleted(ent))
            _popup.PopupEntity(Loc.GetString("wg-oni-tripod-lifted"), ent, ent);
    }

    #endregion
}
