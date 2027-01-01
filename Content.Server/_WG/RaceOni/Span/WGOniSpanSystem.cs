using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server._WG.RaceOni.ShoulderLoad;
using Content.Server._WG.Tether;
using Content.Server.Actions;
using Content.Server.Hands.Systems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.Span;
using Content.Shared._WG.Tether;
using Content.Shared.Alert;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.Span;

/// <summary>
/// An Oni on the edge of one ship takes hold of another that drifts beside it. For up to 45 seconds a rope of their own arms
/// joins the hulls, and anyone who asks is handed across. A touch of the engines on either side breaks it. Nothing is
/// opened and nobody is taken past a wall: the way has to be free for a body.
/// </summary>
public sealed partial class WGOniSpanSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private RopeSystem _ropes = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGOniFeatSystem _feats = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGShoulderLoadSystem _loads = default!;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>How long nobody can take hold of a ship that was let go of or got loose.</summary>
    private static readonly TimeSpan LooseTime = TimeSpan.FromSeconds(30);

    /// <summary>From the middle of an edge tile to the edge, on both sides, in tiles.</summary>
    private const float Edges = 1f;

    /// <summary>How far the Oni can be pushed off their spot before the grip is gone, in tiles.</summary>
    private const float Slack = 0.5f;

    /// <summary>How much looser than the first distance the arms are, so they only pull once the hulls part.</summary>
    private const float Play = 0.1f;

    private static readonly ResPath Sign = new("/Textures/_WG/FontAwesome/Solid/anchor.svg.192dpi.png");
    private static readonly Color SignColor = Color.FromHex("#8fe3a0");
    private static readonly SpriteSpecifier VerbIcon = new SpriteSpecifier.Texture(Sign);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniSpannerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGOniSpannerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGOniSpannerComponent, WGOniSpanActionEvent>(OnAction);
        SubscribeLocalEvent<WGOniSpannerComponent, WGOniSpanDoAfterEvent>(OnReached);
        SubscribeLocalEvent<WGOniSpannerComponent, WGOniPassDoAfterEvent>(OnPassed);
        SubscribeLocalEvent<WGOniSpanComponent, WGOniFeatTouchedEvent>(OnTouched);
        SubscribeLocalEvent<WGOniSpanComponent, GetVerbsEvent<InteractionVerb>>(OnHolderVerbs);
        SubscribeLocalEvent<WGOniSpanComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGOniSpanComponent, WGOniSpanLetGoAlertEvent>(OnLetGo);
        SubscribeLocalEvent<WGOniSpanComponent, VirtualItemDeletedEvent>(OnHandFreed);
        SubscribeLocalEvent<WGOniSpanComponent, DisarmedEvent>(OnShoved, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGOniSpanComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<WGOniGripComponent, InteractHandEvent>(OnGripTouched);
        SubscribeLocalEvent<WGOniGripComponent, GetVerbsEvent<InteractionVerb>>(OnGripVerbs);
        SubscribeLocalEvent<WGOniOtherHullComponent, WGOniOtherHullAlertEvent>(OnOtherHull);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var spans = EntityQueryEnumerator<WGOniSpanComponent, WGOniSpannerComponent>();
        while (spans.MoveNext(out var uid, out var comp, out var spanner))
        {
            if (Breaks((uid, comp), spanner, now) is { } reason)
                End((uid, comp), reason, choice: true);
        }

        var choices = EntityQueryEnumerator<WGOniOtherHullComponent, WGOniSpannerComponent>();
        while (choices.MoveNext(out var uid, out var choice, out var spanner))
        {
            if (now >= choice.Until)
                EndChoice(uid, spanner);
        }

        var loose = EntityQueryEnumerator<WGOniLooseHullComponent>();
        while (loose.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.Until)
                RemCompDeferred<WGOniLooseHullComponent>(uid);
        }

        // A hand on a hull whose owner is gone lets go by itself.
        var grips = EntityQueryEnumerator<WGOniGripComponent>();
        while (grips.MoveNext(out var uid, out var grip))
        {
            if (CompOrNull<WGOniSpanComponent>(grip.Holder)?.Grip != uid)
                QueueDel(uid);
        }
    }

    private void OnMapInit(Entity<WGOniSpannerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGOniSpannerComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        if (TryComp<WGOniSpanComponent>(ent, out var span))
            End((ent.Owner, span), "wg-oni-span-off");
    }

    #region Taking hold

    private void OnAction(Entity<WGOniSpannerComponent> ent, ref WGOniSpanActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (TryComp<WGOniSpanComponent>(ent, out var span))
            End((ent.Owner, span), "wg-oni-span-off");
        else
            args.Handled = TryStart(ent);
    }

    /// <summary>Begins to reach for the ship beside this one, or says why not.</summary>
    public bool TryStart(Entity<WGOniSpannerComponent> ent)
    {
        if (!CanSpan(ent, out var reason, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.ReachTime, new WGOniSpanDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-oni-span-start", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        return true;
    }

    private void OnReached(Entity<WGOniSpannerComponent> ent, ref WGOniSpanDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        TrySpan(ent);
    }

    /// <summary>Takes hold of both hulls at once, checking everything again.</summary>
    public bool TrySpan(Entity<WGOniSpannerComponent> ent)
    {
        if (!CanSpan(ent, out var reason, out var far, out var farSpot))
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        var near = Transform(ent).GridUid!.Value;
        var nearSpot = _transform.GetMoverCoordinates(ent);
        if (!_feats.TryBegin(ent, rooted: true, inviting: true, sign: Sign, color: SignColor))
            return false;

        if (!_virtual.TrySpawnVirtualItemInHand(ent, ent) || !_virtual.TrySpawnVirtualItemInHand(ent, ent))
        {
            _virtual.DeleteInHandsMatching(ent, ent);
            _feats.End(ent);
            return false;
        }

        var now = _timing.CurTime;
        var distance = (_transform.ToMapCoordinates(farSpot.Value).Position - _transform.ToMapCoordinates(nearSpot).Position).Length();
        var span = AddComp<WGOniSpanComponent>(ent);
        span.Near = near;
        span.Far = far.Value;
        span.NearSpot = nearSpot;
        span.FarSpot = farSpot.Value;
        span.Distance = distance;
        span.Ends = now + ent.Comp.HoldTime;
        span.NextStrain = now + Second;
        span.NearHold = SpawnAttachedTo(ent.Comp.Hold, nearSpot);
        span.FarHold = SpawnAttachedTo(ent.Comp.Hold, farSpot.Value);
        span.Grip = SpawnAttachedTo(ent.Comp.Grip, farSpot.Value);
        EnsureComp<WGOniGripComponent>(span.Grip).Holder = ent;

        if (!_ropes.TryCreateRope(span.NearHold, span.FarHold, ent.Comp.Arms, distance + Play, out var rope) || rope is not { } arms)
        {
            End((ent.Owner, span), "wg-oni-span-off");
            return false;
        }

        span.Rope = arms;
        Comp<RopeComponent>(arms).Refundable = false;
        _alerts.ShowAlert(ent, ent.Comp.HoldAlert, cooldown: (now, span.Ends));
        _audio.PlayPvs(ent.Comp.GrabSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-span-set", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Large);
        return true;
    }

    /// <summary>
    /// Whether an Oni can take hold of a second hull from where they stand, and which. If not, the line that says why.
    /// </summary>
    public bool CanSpan(Entity<WGOniSpannerComponent> ent, [NotNullWhen(false)] out string? reason, [NotNullWhen(true)] out EntityUid? far,
        [NotNullWhen(true)] out EntityCoordinates? farSpot)
    {
        far = null;
        farSpot = null;
        if (!_strength.CanBegin(ent, ent.Comp.Stamina, out reason))
            return false;

        if (_strength.IsHeldByOthers(ent))
        {
            reason = "wg-oni-refuse-busy";
            return false;
        }

        var xform = Transform(ent);
        if (xform.GridUid is not { } near || near == xform.MapUid || xform.ParentUid != near)
        {
            reason = "wg-oni-span-no-hull";
            return false;
        }

        if (FindHull(ent, near) is not { } found)
        {
            reason = "wg-oni-span-no-other";
            return false;
        }

        if (_strength.IsProtectedHull(near) || _strength.IsProtectedHull(found.Hull))
        {
            reason = "wg-oni-span-protected";
            return false;
        }

        if (IsLoose(near) || IsLoose(found.Hull))
        {
            reason = "wg-oni-span-loose";
            return false;
        }

        if (IsLeaving(near) || IsLeaving(found.Hull) || Drift(near, found.Hull, _transform.GetMapCoordinates(ent).Position) > ent.Comp.StillSpeed)
        {
            reason = "wg-oni-span-moving";
            return false;
        }

        if (!TryComp<PhysicsComponent>(near, out var one) || !TryComp<PhysicsComponent>(found.Hull, out var two)
            || MathF.Min(Weight(one), Weight(two)) > ent.Comp.MaxMass)
        {
            reason = "wg-oni-span-heavy";
            return false;
        }

        far = found.Hull;
        farSpot = found.Spot;
        return true;
    }

    /// <summary>Whether a hull got out of an Oni's hands a moment ago.</summary>
    private bool IsLoose(EntityUid hull)
    {
        return TryComp<WGOniLooseHullComponent>(hull, out var loose) && _timing.CurTime < loose.Until;
    }

    /// <summary>A hull that can't be moved at all weighs more than anything.</summary>
    private static float Weight(PhysicsComponent body)
    {
        return body.InvMass <= 0f ? float.MaxValue : 1f / body.InvMass;
    }

    /// <summary>The nearest tile of another hull that someone could stand on, with a free way to it.</summary>
    private (EntityUid Hull, EntityCoordinates Spot)? FindHull(Entity<WGOniSpannerComponent> ent, EntityUid near)
    {
        var here = _transform.GetMapCoordinates(ent);
        var reach = ent.Comp.Gap + Edges;
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(here.MapId, Box2.CenteredAround(here.Position, new Vector2(reach * 2f)), ref grids, approx: false, includeMap: false);

        (EntityUid Hull, EntityCoordinates Spot)? best = null;
        var closest = float.MaxValue;
        foreach (var grid in grids)
        {
            if (grid.Owner == near)
                continue;

            foreach (var tile in _map.GetTilesIntersecting(grid.Owner, grid.Comp, new Circle(here.Position, reach)))
            {
                if (!HasRoom(tile))
                    continue;

                var spot = _map.GridTileToLocal(grid.Owner, grid.Comp, tile.GridIndices);
                var there = _transform.ToMapCoordinates(spot);
                var distance = (there.Position - here.Position).Length();
                if (distance >= closest || distance > reach || !IsFree(ent, here, there))
                    continue;

                closest = distance;
                best = (grid.Owner, spot);
            }
        }

        return best;
    }

    private bool HasRoom(TileRef tile)
    {
        return !tile.Tile.IsEmpty && !_turf.IsTileBlocked(tile, CollisionGroup.MobMask);
    }

    /// <summary>Whether a body could float from here to there, past nothing solid.</summary>
    private bool IsFree(EntityUid uid, MapCoordinates from, MapCoordinates to)
    {
        return _interaction.InRangeUnobstructed(from, to, (to.Position - from.Position).Length() + 0.1f, CollisionGroup.MobMask, other => other == uid);
    }

    /// <summary>Whether a ship is in a jump, about to be, or has its engines on.</summary>
    private bool IsLeaving(EntityUid hull)
    {
        return HasComp<FTLComponent>(hull) || TryComp<ShuttleComponent>(hull, out var shuttle)
               && (shuttle.ThrustDirections != DirectionFlag.None || shuttle.WGAngularFiring == true);
    }

    /// <summary>How fast two hulls move past each other at this place, turning counted.</summary>
    private float Drift(EntityUid one, EntityUid two, Vector2 at)
    {
        return (VelocityAt(one, at) - VelocityAt(two, at)).Length();
    }

    private Vector2 VelocityAt(EntityUid hull, Vector2 at)
    {
        if (!TryComp<PhysicsComponent>(hull, out var body))
            return Vector2.Zero;

        var arm = at - _transform.ToMapCoordinates(new EntityCoordinates(hull, body.LocalCenter)).Position;
        var spin = _physics.GetMapAngularVelocity(hull, body);
        return _physics.GetMapLinearVelocity(hull, body) + new Vector2(-spin * arm.Y, spin * arm.X);
    }

    #endregion

    #region Holding

    /// <summary>What ends the hold now, if anything. Also takes what it costs, once a second.</summary>
    private string? Breaks(Entity<WGOniSpanComponent> ent, WGOniSpannerComponent spanner, TimeSpan now)
    {
        var span = ent.Comp;
        if (now >= span.Ends)
            return "wg-oni-span-time";

        if (!_strength.CanKeep(ent) || _strength.IsHeldByOthers(ent) || TerminatingOrDeleted(span.Near) || TerminatingOrDeleted(span.Far)
            || !Exists(span.Rope) || TerminatingOrDeleted(span.Grip) || !span.NearSpot.IsValid(EntityManager) || !span.FarSpot.IsValid(EntityManager))
            return "wg-oni-span-off";

        // A hull that split may have taken either spot along.
        var here = _transform.GetMapCoordinates(ent);
        var near = _transform.ToMapCoordinates(span.NearSpot);
        var far = _transform.ToMapCoordinates(span.FarSpot);
        if (Transform(ent).GridUid != span.Near || Transform(span.Grip).GridUid != span.Far || here.MapId != far.MapId || (here.Position - near.Position).Length() > Slack)
            return "wg-oni-span-off";

        if (IsLeaving(span.Near) || IsLeaving(span.Far) || Drift(span.Near, span.Far, here.Position) > spanner.BreakSpeed
            || (far.Position - near.Position).Length() > span.Distance + spanner.Stretch)
            return "wg-oni-span-torn";

        if (now < span.NextStrain)
            return null;

        span.NextStrain = now + Second;
        var stretched = CompOrNull<RopeComponent>(span.Rope)?.Strain ?? 0f;
        return _strength.Strain(ent, spanner.Stamina + spanner.PullStamina * Math.Clamp(stretched, 0f, 1f)) ? null : "wg-oni-span-spent";
    }

    /// <summary>Lets go of both ships. If the grip was broken, the Oni can still go with the other one for a moment.</summary>
    public void End(Entity<WGOniSpanComponent> ent, string reason, bool choice = false)
    {
        var span = ent.Comp;
        // This goes first, so the empty hands don't come back here.
        RemComp<WGOniSpanComponent>(ent);
        QueueDel(span.Grip);
        QueueDel(span.NearHold);
        QueueDel(span.FarHold);
        if (Exists(span.Rope))
            _ropes.BreakRope(span.Rope);

        // Either ship may have been the one that wanted to leave.
        if (span.Rope.IsValid())
        {
            Loosen(span.Near);
            Loosen(span.Far);
        }

        if (TerminatingOrDeleted(ent))
            return;

        _feats.End(ent);
        _virtual.DeleteInHandsMatching(ent, ent);
        _popup.PopupEntity(Loc.GetString(reason, ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Large);
        if (!TryComp<WGOniSpannerComponent>(ent, out var spanner))
            return;

        _alerts.ClearAlert(ent, spanner.HoldAlert);
        if (!choice || !_strength.CanKeep(ent) || !span.FarSpot.IsValid(EntityManager))
            return;

        var now = _timing.CurTime;
        var other = EnsureComp<WGOniOtherHullComponent>(ent);
        other.Spot = span.FarSpot;
        other.Until = now + spanner.ChoiceTime;
        _alerts.ShowAlert(ent, spanner.ChoiceAlert, cooldown: (now, other.Until));
    }

    private void Loosen(EntityUid hull)
    {
        if (!TerminatingOrDeleted(hull))
            EnsureComp<WGOniLooseHullComponent>(hull).Until = _timing.CurTime + LooseTime;
    }

    private void EndChoice(EntityUid uid, WGOniSpannerComponent spanner)
    {
        RemComp<WGOniOtherHullComponent>(uid);
        _alerts.ClearAlert(uid, spanner.ChoiceAlert);
    }

    /// <summary>Goes with the other ship, if it is still in reach.</summary>
    private void OnOtherHull(Entity<WGOniOtherHullComponent> ent, ref WGOniOtherHullAlertEvent args)
    {
        if (args.Handled || !TryComp<WGOniSpannerComponent>(ent, out var spanner))
            return;

        args.Handled = true;
        // Nobody goes along who didn't agree to it. They can be put down and the alert clicked again.
        if (HasComp<WGOniFeatComponent>(ent) || _strength.HasPassenger(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-refuse-busy"), ent, ent);
            return;
        }

        var spot = ent.Comp.Spot;
        var inTime = _timing.CurTime < ent.Comp.Until;
        EndChoice(ent, spanner);
        if (!inTime || !spot.IsValid(EntityManager) || !_strength.CanKeep(ent) || _strength.IsHeldByOthers(ent))
            return;

        var here = _transform.GetMapCoordinates(ent);
        var there = _transform.ToMapCoordinates(spot);
        if (here.MapId != there.MapId || (there.Position - here.Position).Length() > spanner.Gap + Edges + spanner.Stretch * 2f || !IsFree(ent, here, there))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-span-too-far"), ent, ent);
            return;
        }

        // Whoever or whatever they drag stays on this side, or they stay with it.
        if (CompOrNull<PullerComponent>(ent)?.Pulling is { } dragged && TryComp<PullableComponent>(dragged, out var pullable)
            && !_pulling.TryStopPull(dragged, pullable))
            return;

        _transform.SetCoordinates(ent, spot);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _popup.PopupEntity(Loc.GetString("wg-oni-span-other", ("user", Identity.Entity(ent, EntityManager))), ent);
    }

    private void OnLetGo(Entity<WGOniSpanComponent> ent, ref WGOniSpanLetGoAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        End(ent, "wg-oni-span-off");
    }

    private void OnHandFreed(Entity<WGOniSpanComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.User == ent.Owner && args.BlockingEntity == ent.Owner)
            End(ent, "wg-oni-span-off");
    }

    private void OnShoved(Entity<WGOniSpanComponent> ent, ref DisarmedEvent args)
    {
        if (!args.Handled)
            End(ent, "wg-oni-span-torn", choice: true);
    }

    private void OnDetached(Entity<WGOniSpanComponent> ent, ref PlayerDetachedEvent args)
    {
        End(ent, "wg-oni-span-off");
    }

    private void OnExamined(Entity<WGOniSpanComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-oni-span-examine", ("user", Identity.Entity(ent, EntityManager)),
            ("seconds", (int) Math.Ceiling(Math.Max(0, (ent.Comp.Ends - _timing.CurTime).TotalSeconds)))));
    }

    #endregion

    #region Handing across

    private void OnTouched(Entity<WGOniSpanComponent> ent, ref WGOniFeatTouchedEvent args)
    {
        TryPass(ent, args.User, ent);
    }

    private void OnGripTouched(Entity<WGOniGripComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !TryComp<WGOniSpanComponent>(ent.Comp.Holder, out var span))
            return;

        args.Handled = true;
        TryPass((ent.Comp.Holder, span), args.User, ent);
    }

    private void OnHolderVerbs(Entity<WGOniSpanComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddPassVerb(ent, ent, ref args);
    }

    private void OnGripVerbs(Entity<WGOniGripComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (TryComp<WGOniSpanComponent>(ent.Comp.Holder, out var span))
            AddPassVerb((ent.Comp.Holder, span), ent, ref args);
    }

    private void AddPassVerb(Entity<WGOniSpanComponent> ent, EntityUid at, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.User == ent.Owner)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Act = () => TryPass(ent, user, at),
            Text = Loc.GetString("wg-oni-span-verb-pass"),
            Message = Loc.GetString("wg-oni-span-verb-pass-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Begins to hand someone across, from whichever side they are on.</summary>
    public bool TryPass(Entity<WGOniSpanComponent> ent, EntityUid user, EntityUid at)
    {
        if (!TryComp<WGOniSpannerComponent>(ent, out var spanner) || !CanPass(ent, user, at, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-span-no-pass"), user, user);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, spanner.PassTime, new WGOniPassDoAfterEvent(), ent, at)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
        });
    }

    private void OnPassed(Entity<WGOniSpannerComponent> ent, ref WGOniPassDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } at || !TryComp<WGOniSpanComponent>(ent, out var span))
            return;

        args.Handled = true;
        var user = args.User;
        if (!CanPass((ent.Owner, span), user, at, out var spot, out var loadSpot))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-span-no-pass"), user, user);
            return;
        }

        var load = CompOrNull<PullerComponent>(user)?.Pulling;
        if (load is { } dragged && TryComp<PullableComponent>(dragged, out var pullable))
            _pulling.TryStopPull(dragged, pullable);

        _transform.SetCoordinates(user, spot.Value);
        _physics.SetLinearVelocity(user, Vector2.Zero);
        if (load is { } brought && loadSpot is { } beside)
        {
            _transform.SetCoordinates(brought, beside);
            _physics.SetLinearVelocity(brought, Vector2.Zero);
            _pulling.TryStartPull(user, brought);
        }

        _audio.PlayPvs(ent.Comp.PassSound, user);
        _popup.PopupEntity(Loc.GetString("wg-oni-span-passed", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(user, EntityManager))), user);
    }

    /// <summary>
    /// Whether someone can be handed across now, where they come out, and where whatever they drag does. The way is
    /// checked from where they are to the near end, and from there over the gap.
    /// </summary>
    private bool CanPass(Entity<WGOniSpanComponent> ent, EntityUid user, EntityUid at, [NotNullWhen(true)] out EntityCoordinates? spot, out EntityCoordinates? loadSpot)
    {
        spot = null;
        loadSpot = null;
        if (user == ent.Owner || !HasComp<MobStateComponent>(user) || HasComp<WGOniFeatComponent>(user) || !_strength.CanKeep(user) || _strength.IsHeldByOthers(user)
            || _strength.HasPassenger(user))
            return false;

        // By the hull they are on, and for someone who floats between by the hand they took.
        var hull = Transform(user).GridUid;
        var toFar = hull == ent.Comp.Near || hull != ent.Comp.Far && at == ent.Owner;
        var (from, to) = toFar ? (ent.Comp.NearSpot, ent.Comp.FarSpot) : (ent.Comp.FarSpot, ent.Comp.NearSpot);
        var here = _transform.GetMapCoordinates(user);
        var start = _transform.ToMapCoordinates(from);
        var end = _transform.ToMapCoordinates(to);
        if (here.MapId != end.MapId || !IsFree(user, here, start) || !IsFree(user, start, end))
            return false;

        if (CompOrNull<PullerComponent>(user)?.Pulling is { } load)
        {
            // Nobody is taken across who didn't ask for it themselves, on wheels or in a box either.
            if (Transform(load).Anchored || HasComp<MobStateComponent>(load) || _strength.IsSatOn(load) || _loads.HasSomeoneInside(load) || Beside(to) is not { } beside)
                return false;

            loadSpot = beside;
        }

        spot = to;
        return true;
    }

    /// <summary>A free tile next to a spot, on the same hull, for something that is dragged along.</summary>
    private EntityCoordinates? Beside(EntityCoordinates spot)
    {
        if (_transform.GetGrid(spot) is not { } hull || !TryComp<MapGridComponent>(hull, out var grid))
            return null;

        var from = _map.TileIndicesFor(hull, grid, spot);
        foreach (var way in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
        {
            if (!_map.TryGetTileRef(hull, grid, from + way, out var tile) || !HasRoom(tile))
                continue;

            var beside = _map.GridTileToLocal(hull, grid, tile.GridIndices);
            if (IsFree(EntityUid.Invalid, _transform.ToMapCoordinates(spot), _transform.ToMapCoordinates(beside)))
                return beside;
        }

        return null;
    }

    #endregion
}
