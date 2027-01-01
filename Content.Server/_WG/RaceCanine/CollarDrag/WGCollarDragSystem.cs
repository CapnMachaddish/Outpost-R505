using System.Linq;
using Content.Server._WG.DownedFriend;
using Content.Server._WG.RaceCanine.Pack;
using Content.Shared._WG.RaceCanine.CollarDrag;
using Content.Shared._WG.RaceCanine.Mouth;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceCanine.CollarDrag;

/// <summary>
/// Takes a downed packmate by the collar and drags them without a hand. It is an ordinary pull underneath, so
/// everything that ends a pull ends it, and the one dragged can struggle free.
/// </summary>
public sealed partial class WGCollarDragSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCanineMouthSystem _mouth = default!;
    [Dependency] private WGDownedFriendSystem _downed = default!;
    [Dependency] private WGPackSystem _pack = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    private readonly HashSet<EntityUid> _dragging = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCollarDraggerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCollarDragComponent, PullStoppedMessage>(OnPullStopped);
        SubscribeLocalEvent<WGCollarDragComponent, WGMouthLetGoAlertEvent>(OnLetGo);
        SubscribeLocalEvent<WGCollarDragComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Lets go of a friend who got up or left the pack, and when the dragger can't hold on.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_dragging.Count == 0 || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        foreach (var uid in _dragging.ToArray())
        {
            if (!TryComp<WGCollarDragComponent>(uid, out var drag))
                _dragging.Remove(uid);
            else if (!_downed.IsDowned(drag.Friend) || !_pack.IsMember(uid, drag.Friend) || !_mouth.CanAct(uid, popup: false))
                Stop((uid, drag));
        }
    }

    private void OnGetVerbs(Entity<WGCollarDraggerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        // Offered on anyone who is down: only for the pack, it would tell who is behind a mask.
        if (!args.CanInteract || !args.CanAccess || target == args.User || !_downed.IsDowned(target) || HasComp<WGCollarDragComponent>(ent))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryDrag(ent, target),
            Text = Loc.GetString("wg-canine-drag-verb"),
            Message = Loc.GetString("wg-canine-drag-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Takes a downed packmate by the collar.</summary>
    public bool TryDrag(EntityUid uid, EntityUid friend)
    {
        if (!TryComp<PullerComponent>(uid, out var puller) || !_downed.IsDowned(friend) || !_mouth.CanBite(uid))
            return false;

        if (!_pack.IsMember(uid, friend))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-drag-stranger"), uid, uid);
            return false;
        }

        // A pull by hand has to end first, or its hand stays taken.
        if (puller.Pulling is { } current && TryComp<PullableComponent>(current, out var pulled) && !_pulling.TryStopPull(current, pulled, uid))
            return false;

        var neededHands = puller.NeedsHands;
        _pulling.WgSetNeedsHands((uid, puller), false);
        if (!_pulling.TryStartPull(uid, friend, puller))
        {
            _pulling.WgSetNeedsHands((uid, puller), neededHands);
            _popup.PopupEntity(Loc.GetString("wg-canine-drag-cannot"), uid, uid);
            return false;
        }

        var drag = EnsureComp<WGCollarDragComponent>(uid);
        drag.Friend = friend;
        drag.NeededHands = neededHands;
        Dirty(uid, drag);
        EnsureComp<WGMouthFullComponent>(uid);
        _dragging.Add(uid);
        _speed.RefreshMovementSpeedModifiers(uid);
        _popup.PopupEntity(Loc.GetString("wg-canine-drag-start",
            ("user", Identity.Entity(uid, EntityManager)), ("target", Identity.Entity(friend, EntityManager))), uid);
        return true;
    }

    private void OnLetGo(Entity<WGCollarDragComponent> ent, ref WGMouthLetGoAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Stop(ent);
    }

    private void OnPullStopped(Entity<WGCollarDragComponent> ent, ref PullStoppedMessage args)
    {
        if (args.PullerUid == ent.Owner && args.PulledUid == ent.Comp.Friend)
            RemComp<WGCollarDragComponent>(ent);
    }

    private void Stop(Entity<WGCollarDragComponent> ent)
    {
        // Ending the pull takes the component off.
        if (TryComp<PullableComponent>(ent.Comp.Friend, out var pullable) && pullable.Puller == ent.Owner)
            _pulling.TryStopPull(ent.Comp.Friend, pullable);

        RemComp<WGCollarDragComponent>(ent);
    }

    private void OnShutdown(Entity<WGCollarDragComponent> ent, ref ComponentShutdown args)
    {
        _dragging.Remove(ent);
        if (TerminatingOrDeleted(ent))
            return;

        RemComp<WGMouthFullComponent>(ent);
        if (TryComp<PullerComponent>(ent, out var puller))
            _pulling.WgSetNeedsHands((ent, puller), ent.Comp.NeededHands);
    }
}
