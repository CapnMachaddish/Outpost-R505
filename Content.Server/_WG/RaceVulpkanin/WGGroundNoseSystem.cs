using System.Numerics;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// The Dig and Sniff the ground actions, and the moment a digger stands still. What there is to find or dig belongs
/// to the systems that answer its events.
/// </summary>
public sealed partial class WGGroundNoseSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGNoseSystem _nose = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>How long a digger has to stand still before its nose finds anything by itself, and how often it does if it stays.</summary>
    private static readonly TimeSpan StillFor = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CueInterval = TimeSpan.FromSeconds(15);

    /// <summary>Seconds a cue stays on the screen.</summary>
    public const float CueSeconds = 5f;

    private const float StillRange = 0.1f;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPawDiggerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGPawDiggerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPawDiggerComponent, WGDigActionEvent>(OnDig);
        SubscribeLocalEvent<WGPawDiggerComponent, WGSniffGroundActionEvent>(OnSniffGround);
        SubscribeLocalEvent<WGPawDiggerComponent, WGSniffGroundDoAfterEvent>(OnGroundSniffed);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;
        var diggers = EntityQueryEnumerator<WGPawDiggerComponent, ActorComponent, TransformComponent>();
        while (diggers.MoveNext(out var uid, out var digger, out _, out var xform))
        {
            if (Vector2.DistanceSquared(xform.LocalPosition, digger.LastPosition) > StillRange * StillRange)
            {
                digger.LastPosition = xform.LocalPosition;
                digger.StillSince = now;
                digger.NextCue = now;
                continue;
            }

            if (now < digger.NextCue || now - digger.StillSince < StillFor
                || !_ground.TryGetGround(uid, out _, out _) || !_nose.CanSmell(uid, popup: false))
                continue;

            digger.NextCue = now + CueInterval;
            var settled = new WGNoseSettledEvent();
            RaiseLocalEvent(uid, ref settled);
        }
    }

    private void OnMapInit(Entity<WGPawDiggerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.DigActionEntity, ent.Comp.DigAction);
        _actions.AddAction(ent, ref ent.Comp.SniffActionEntity, ent.Comp.SniffAction);
    }

    private void OnShutdown(Entity<WGPawDiggerComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        foreach (var action in new[] { ent.Comp.DigActionEntity, ent.Comp.SniffActionEntity })
        {
            if (action is not { } uid)
                continue;

            _actions.RemoveAction(ent, uid);
            QueueDel(uid);
        }
    }

    private void OnDig(Entity<WGPawDiggerComponent> ent, ref WGDigActionEvent args)
    {
        if (args.Handled || !_nose.CanAct(ent))
            return;

        args.Handled = true;
        var dig = new WGPawDigEvent();
        RaiseLocalEvent(ent, ref dig);
    }

    private void OnSniffGround(Entity<WGPawDiggerComponent> ent, ref WGSniffGroundActionEvent args)
    {
        if (args.Handled || !_nose.CanSmell(ent))
            return;

        if (!_ground.TryGetGround(ent, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-dig-no-ground"), ent, ent);
            return;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.SniffDelay, new WGSniffGroundDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = false,
            }))
            return;

        args.Handled = true;
        _nose.PlaySniff(ent);
    }

    private void OnGroundSniffed(Entity<WGPawDiggerComponent> ent, ref WGSniffGroundDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_nose.CanSmell(ent) || !_ground.TryGetGround(ent, out _, out _))
            return;

        var sniffed = new WGGroundSniffedEvent();
        RaiseLocalEvent(ent, ref sniffed);
        if (!sniffed.Found)
            _popup.PopupEntity(Loc.GetString("wg-dig-nothing-buried"), ent, ent);
    }
}
