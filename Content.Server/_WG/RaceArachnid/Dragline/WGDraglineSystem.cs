using System.Numerics;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Tether;
using Content.Server.Administration.Logs;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.RaceArachnid.Dragline;
using Content.Shared._WG.Tether;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceArachnid.Dragline;

/// <summary>
/// A lifeline of silk from a hull to its spinner, who can also clip a drifting person or a loose thing to it and reel
/// them home. The Tether module's ropes draw it, cut it and part it when it is overstretched. They carry no force here:
/// WGDraglineSystem.Pull.cs moves the drifting bodies only, so no hull is ever pulled.
/// </summary>
public sealed partial class WGDraglineSystem : VirtualController
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RopeSystem _ropes = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGSilkSystem _silk = default!;

    /// <summary>How close the spinner has to be to what it clips on.</summary>
    private const float ClipRange = 1.5f;

    /// <summary>How far the two may drift apart, or shift round each other, while one is clipped on.</summary>
    private const float ClipShift = 0.5f;

    private static readonly SpriteSpecifier ClipIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/anchor.svg.192dpi.png"));

    private static readonly SpriteSpecifier UnclipIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/xmark.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        // After the mobs' own movement, which sets their speed anew each tick, and before the ropes ask whether they
        // are overstretched, as their length follows whoever is on them.
        UpdatesAfter.Add(typeof(MoverController));
        UpdatesBefore.Add(typeof(RopeSystem));
        base.Initialize();
        SubscribeLocalEvent<WGDraglineComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGDraglineComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGDraglineComponent, WGFixDraglineEvent>(OnFix);
        SubscribeLocalEvent<WGDraglineComponent, WGFixDraglineDoAfterEvent>(OnFixed);
        SubscribeLocalEvent<WGDraglineHolderComponent, WGReelDraglineEvent>(OnReel);
        SubscribeLocalEvent<WGDraglineHolderComponent, WGDropDraglineEvent>(OnDrop);
        SubscribeLocalEvent<WGDraglineHolderComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGDraglineHolderComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGDraglineHolderComponent, DoAfterAttemptEvent<WGClipDraglineDoAfterEvent>>(OnClipAttempt);
        SubscribeLocalEvent<WGDraglineHolderComponent, WGClipDraglineDoAfterEvent>(OnClipped);
        SubscribeLocalEvent<WGDraglineHolderComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGDraglineHolderComponent, ComponentShutdown>(OnHolderShutdown);
        SubscribeLocalEvent<WGDraglineEndComponent, RopeCoilTargetAttemptEvent>(OnCoil);
        SubscribeLocalEvent<DockEvent>(OnDock);
    }

    private void OnMapInit(Entity<WGDraglineComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGDraglineComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
        RemComp<WGDraglineHolderComponent>(ent);
    }

    #region Fixing it

    private void OnFix(Entity<WGDraglineComponent> ent, ref WGFixDraglineEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_turf.GetTileRef(args.Target) is { } turf)
            TryFix(ent, turf.GridUid, turf.GridIndices);
        else
            _silk.Tell(ent, "wg-dragline-no-hull");
    }

    /// <summary>Starts to fix a line to a tile of hull, or tells the spinner why it can't.</summary>
    public bool TryFix(Entity<WGDraglineComponent> ent, EntityUid grid, Vector2i tile)
    {
        if (!CanFix(ent, grid, tile) || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.FixTime, new WGFixDraglineDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnWeightlessMove = false,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        ent.Comp.Fixing = (grid, tile);
        return true;
    }

    private bool CanFix(Entity<WGDraglineComponent> ent, EntityUid gridUid, Vector2i tile)
    {
        if (!_silk.CanAct(ent, standing: false) || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var refusal = HasComp<WGDraglineEndComponent>(ent) || HasComp<RopeAttachPointComponent>(ent) ? "wg-dragline-already"
            : _containers.IsEntityInContainer(ent) ? "wg-arachnid-refuse-out"
            : HasComp<MapComponent>(gridUid) ? "wg-dragline-ground"
            : !_maps.TryGetTileRef(gridUid, grid, tile, out var turf) || turf.Tile.IsEmpty ? "wg-dragline-no-hull"
            : !_silk.Reaches(ent, (gridUid, grid), tile) ? "wg-arachnid-refuse-far"
            : null;
        if (refusal != null)
        {
            _silk.Tell(ent, refusal);
            return false;
        }

        return _silk.HasSilk(ent, ent.Comp.SilkCost);
    }

    private void OnFixed(Entity<WGDraglineComponent> ent, ref WGFixDraglineDoAfterEvent args)
    {
        if (args.Handled || ent.Comp.Fixing is not { } fixing)
            return;

        args.Handled = true;
        ent.Comp.Fixing = null;
        if (args.Cancelled || !CanFix(ent, fixing.Grid, fixing.Tile) || !TryComp<MapGridComponent>(fixing.Grid, out var grid)
            || !_silk.TrySpend(ent, ent.Comp.SilkCost))
            return;

        Attach(ent, SpawnAttachedTo(ent.Comp.Anchor, _silk.CenterOf((fixing.Grid, grid), fixing.Tile)));
    }

    private void Attach(Entity<WGDraglineComponent> ent, EntityUid anchor)
    {
        EnsureComp<WGDraglineEndComponent>(anchor);
        AddEnd(ent, 2); // one to the hull, one to a load

        if (!_ropes.TryCreateRope(anchor, ent, ent.Comp.RopeType, ent.Comp.Length, out var rope) || rope is not { } line)
        {
            RemoveEnd(ent);
            QueueDel(anchor);
            return;
        }

        Comp<RopeComponent>(line).Refundable = false;
        var holder = EnsureComp<WGDraglineHolderComponent>(ent);
        holder.Anchor = anchor;
        holder.Rope = line;
        holder.Map = Transform(ent).MapUid;
        holder.Player = PlayerIn(ent);
        _actions.AddAction(ent, ref holder.ReelActionEntity, ent.Comp.ReelAction);
        _actions.AddAction(ent, ref holder.DropActionEntity, ent.Comp.DropAction);
        _silk.Tell(ent, "wg-dragline-fixed");
    }

    #endregion

    #region Letting go

    private void OnDrop(Entity<WGDraglineHolderComponent> ent, ref WGDropDraglineEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        End(ent, "wg-dragline-dropped");
    }

    /// <summary>Ends a line, with whatever is clipped to it.</summary>
    public void End(EntityUid holder, string message)
    {
        if (RemComp<WGDraglineHolderComponent>(holder) && !TerminatingOrDeleted(holder))
            _silk.Tell(holder, message);
    }

    /// <summary>The body on the line is put away, and the new shape has none.</summary>
    private void OnPolymorphed(Entity<WGDraglineHolderComponent> ent, ref PolymorphedEvent args)
    {
        End(ent, "wg-dragline-parted");
    }

    private void OnHolderShutdown(Entity<WGDraglineHolderComponent> ent, ref ComponentShutdown args)
    {
        Unclip(ent);
        if (Exists(ent.Comp.Rope))
            _ropes.BreakRope(ent.Comp.Rope);

        if (!TerminatingOrDeleted(ent.Comp.Anchor))
            QueueDel(ent.Comp.Anchor);

        if (ent.Comp.Asked is { } asked && TryComp<WGDraglineComponent>(ent, out var spinner) && !TerminatingOrDeleted(asked))
            _ask.TryWithdraw(ent, asked, spinner.Alert);

        if (TerminatingOrDeleted(ent))
            return;

        RemoveEnd(ent);
        _actions.RemoveAction(ent.Owner, ent.Comp.ReelActionEntity);
        _actions.RemoveAction(ent.Owner, ent.Comp.DropActionEntity);
    }

    /// <summary>Lets go of whoever or whatever is clipped on.</summary>
    private void Unclip(Entity<WGDraglineHolderComponent> ent)
    {
        if (ent.Comp.Load is not { } load)
            return;

        var strand = ent.Comp.Strand;
        ent.Comp.Load = null;
        ent.Comp.Strand = null;
        ent.Comp.LoadPlayer = null;
        if (strand is { } line && Exists(line))
            _ropes.BreakRope(line);

        if (!TerminatingOrDeleted(load))
            RemoveEnd(load);
    }

    private void AddEnd(EntityUid uid, int ropes)
    {
        EnsureComp<WGDraglineEndComponent>(uid);
        var point = EnsureComp<RopeAttachPointComponent>(uid);
        point.MaxRopes = ropes;
        Dirty(uid, point);
    }

    private void RemoveEnd(EntityUid uid)
    {
        RemComp<RopeAttachPointComponent>(uid);
        RemComp<WGDraglineEndComponent>(uid);
    }

    /// <summary>Silk holds a person. Another rope tied on would join two hulls through one.</summary>
    private void OnCoil(Entity<WGDraglineEndComponent> ent, ref RopeCoilTargetAttemptEvent args)
    {
        args.AttachPoint = null;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-dragline-no-rope"), ent, args.User);
    }

    private void OnDock(DockEvent args)
    {
        var ended = new List<EntityUid>();
        var query = EntityQueryEnumerator<WGDraglineHolderComponent>();
        while (query.MoveNext(out var uid, out var line))
        {
            if (!TerminatingOrDeleted(line.Anchor) && Transform(line.Anchor).GridUid is { } grid && (grid == args.GridAUid || grid == args.GridBUid))
                ended.Add(uid);
        }

        foreach (var uid in ended)
        {
            End(uid, "wg-dragline-docked");
        }
    }

    #endregion

    #region Clipping someone on

    private void OnGetVerbs(Entity<WGDraglineHolderComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User)
            return;

        var target = args.Target;
        if (ent.Comp.Load == target)
        {
            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString("wg-dragline-verb-unclip"),
                Icon = UnclipIcon,
                Act = () => Unclip(ent),
            });
            return;
        }

        if (ent.Comp.Load != null || !TryComp<WGDraglineComponent>(ent, out var spinner) || !IsLoad(spinner, target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-dragline-verb-clip"),
            Message = Loc.GetString("wg-dragline-verb-clip-message"),
            Icon = ClipIcon,
            Act = () => TryClip(ent, target),
        });
    }

    /// <summary>People and loose things. Never a hull, a vehicle or a mech.</summary>
    private bool IsLoad(WGDraglineComponent spinner, EntityUid target)
    {
        return !HasComp<MapGridComponent>(target)
               && !_whitelist.IsBlacklistPass(spinner.NoLoads, target)
               && (HasComp<MobStateComponent>(target) || _whitelist.IsWhitelistPass(spinner.Loads, target));
    }

    /// <summary>
    /// Whether there is a person or an animal anywhere inside or on something. They can't be asked, so it isn't towed. The
    /// spinner is told no more than that the line won't hold it.
    /// </summary>
    private bool HoldsSomeone(EntityUid uid)
    {
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<MobStateComponent>(child) || HoldsSomeone(child))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Clips a drifting body or thing to the line. Someone awake is asked first, and so is a creature that can't answer,
    /// which then never agrees.
    /// </summary>
    public bool TryClip(Entity<WGDraglineHolderComponent> ent, EntityUid target)
    {
        if (!TryComp<WGDraglineComponent>(ent, out var spinner) || IsClipping(ent) || !CanClip(ent, spinner, target))
            return false;

        if (!CanAnswer(target))
            return StartClip(ent, spinner, target, false);

        var name = Identity.Entity(target, EntityManager);
        if (!_ask.TryAsk(ent, target, spinner.Alert, spinner.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-dragline-asked-already", ("target", name)), ent, ent);
            return false;
        }

        ent.Comp.Asked = target;
        _popup.PopupEntity(Loc.GetString("wg-dragline-ask-self", ("target", name)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-dragline-ask-target", ("spinner", Identity.Entity(ent, EntityManager))), ent, target);
        return true;
    }

    /// <summary>Whether someone is awake, and so has a say in it.</summary>
    private bool CanAnswer(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) && _mobState.IsAlive(uid) && !HasComp<SleepingComponent>(uid);
    }

    private void OnAccepted(Entity<WGDraglineHolderComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (!TryComp<WGDraglineComponent>(ent, out var spinner) || args.Alert != spinner.Alert)
            return;

        ent.Comp.Asked = null;
        if (IsClipping(ent) || !CanClip(ent, spinner, args.Asked) || !StartClip(ent, spinner, args.Asked, true))
            _popup.PopupEntity(Loc.GetString("wg-dragline-cannot", ("spinner", Identity.Entity(ent, EntityManager))), ent, args.Asked);
    }

    /// <summary>One at a time, so that a yes can only ever count for the one it came from.</summary>
    private bool IsClipping(Entity<WGDraglineHolderComponent> ent)
    {
        if (ent.Comp.Clipping == null)
            return false;

        _silk.Tell(ent, "wg-dragline-clipping");
        return true;
    }

    /// <summary>Starts to clip someone on. <paramref name="agreed"/> is their yes, and is good for this one time.</summary>
    private bool StartClip(Entity<WGDraglineHolderComponent> ent, WGDraglineComponent spinner, EntityUid target, bool agreed)
    {
        // The attempt event asks how they shift against each other: both drift, so neither is ever still.
        ent.Comp.ClipOffset = Offset(ent, target);
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, spinner.ClipTime, new WGClipDraglineDoAfterEvent(), ent, target)
            {
                BreakOnDamage = true,
                NeedHand = true,
                DistanceThreshold = ClipRange,
                AttemptFrequency = AttemptFrequency.EveryTick,
            }))
            return false;

        ent.Comp.Clipping = target;
        ent.Comp.ClipAgreed = agreed;
        return true;
    }

    private void OnClipAttempt(Entity<WGDraglineHolderComponent> ent, ref DoAfterAttemptEvent<WGClipDraglineDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } target || TerminatingOrDeleted(target)
            || (Offset(ent, target) - ent.Comp.ClipOffset).Length() > ClipShift)
            args.Cancel();
    }

    private void OnClipped(Entity<WGDraglineHolderComponent> ent, ref WGClipDraglineDoAfterEvent args)
    {
        // However it ended, the yes is used up.
        var agreed = ent.Comp.ClipAgreed;
        ent.Comp.Clipping = null;
        ent.Comp.ClipAgreed = false;
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (!TryComp<WGDraglineComponent>(ent, out var spinner) || !CanClip(ent, spinner, target))
            return;

        // Came to in the meantime, and was never asked.
        if (CanAnswer(target) && !agreed)
        {
            _silk.Tell(ent, "wg-dragline-woke");
            return;
        }

        AddEnd(target, 1);
        if (!_ropes.TryCreateRope(ent, target, spinner.RopeType, spinner.ClipLength * 2f, out var rope) || rope is not { } strand)
        {
            RemoveEnd(target);
            return;
        }

        Comp<RopeComponent>(strand).Refundable = false;
        ent.Comp.Load = target;
        ent.Comp.Strand = strand;
        ent.Comp.LoadPlayer = PlayerIn(target);
        _popup.PopupEntity(Loc.GetString("wg-dragline-clipped", ("target", Identity.Entity(target, EntityManager))), ent, ent);
        if (HasComp<ActorComponent>(target))
            _popup.PopupEntity(Loc.GetString("wg-dragline-clipped-target"), target, target, PopupType.Medium);

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):actor} clipped {ToPrettyString(target):target} to a dragline");
    }

    private bool CanClip(Entity<WGDraglineHolderComponent> ent, WGDraglineComponent spinner, EntityUid target)
    {
        if (!_silk.CanAct(ent, standing: false))
            return false;

        var refusal = ent.Comp.Load != null ? "wg-dragline-busy"
            : TerminatingOrDeleted(target) || !IsLoad(spinner, target) || HoldsSomeone(target) ? "wg-dragline-wrong"
            : HasComp<RopeAttachPointComponent>(target) || HasComp<WGDraglineEndComponent>(target) ? "wg-dragline-taken"
            : _containers.IsEntityInContainer(target) || !IsFree(target) || PulledByOther(target, ent) ? "wg-dragline-held"
            : !Drifts(target) ? "wg-dragline-not-drifting"
            : !_interaction.InRangeUnobstructed(ent.Owner, target, ClipRange) ? "wg-arachnid-refuse-far"
            : !_hands.TryGetEmptyHand(ent, out _) ? "wg-dragline-hand"
            : null;
        if (refusal == null)
            return true;

        _silk.Tell(ent, refusal);
        return false;
    }

    /// <summary>Whether a body moves by itself: not anchored, not strapped in, and not a fixture.</summary>
    private bool IsFree(EntityUid uid)
    {
        return !Transform(uid).Anchored
               && TryComp<PhysicsComponent>(uid, out var body) && body.BodyType is BodyType.Dynamic or BodyType.KinematicController
               && !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled);
    }

    private bool PulledByOther(EntityUid uid, EntityUid user)
    {
        return TryComp<PullableComponent>(uid, out var pullable) && pullable.Puller is { } puller && puller != user;
    }

    private Vector2 Offset(EntityUid from, EntityUid to)
    {
        return TransformSystem.GetWorldPosition(to) - TransformSystem.GetWorldPosition(from);
    }

    private NetUserId? PlayerIn(EntityUid uid)
    {
        return CompOrNull<ActorComponent>(uid)?.PlayerSession.UserId;
    }

    /// <summary>Whether a player who was on the line has left the server.</summary>
    private bool HasLeft(NetUserId? player)
    {
        return player != null && (!_players.TryGetSessionById(player, out var session) || session.Status == SessionStatus.Disconnected);
    }

    #endregion
}
