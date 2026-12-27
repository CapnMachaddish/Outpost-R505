using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Power.EntitySystems;
using Content.Server._WG.Synthetics;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// Ties people up in silk: to the bed they are strapped to, or else to a wall next to where they lie, as a xenonid nests
/// a host. They can struggle loose in a minute; anyone else can tear or cut the silk in a few seconds.
/// </summary>
public sealed partial class WebSpinnerSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly Direction[] Sides = { Direction.North, Direction.South, Direction.East, Direction.West };
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>How far from the middle of a wall its web is, just clear of its face.</summary>
    private const float WallOffset = 0.55f;

    /// <summary>How far someone can be from a web and still be taken to have come out of it.</summary>
    private const float FreedRange = 0.3f;

    private TimeSpan _nextCheck;

    /// <summary>Where someone would be tied up: a bed, or a side of a wall.</summary>
    private readonly record struct Spot(EntityUid? Bed, EntityUid Wall, Direction Side, EntityCoordinates At, EntityCoordinates Floor);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWebSpinnerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGWebSpinnerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGWebSpinnerComponent, WGWebUpActionEvent>(OnWebUp);
        SubscribeLocalEvent<WGWebSpinnerComponent, WGWebUpDoAfterEvent>(OnWebbedUp);
        SubscribeLocalEvent<WGSpunWebComponent, InteractHandEvent>(OnTouched, before: new[] { typeof(SharedBuckleSystem) });
        SubscribeLocalEvent<WGSpunWebComponent, WGTearWebDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGSpunWebComponent, EntityTerminatingEvent>(OnWebGone);
        SubscribeLocalEvent<WGWebbedComponent, WGWebUnbuckleEvent>(OnUnbuckle);
        SubscribeLocalEvent<WGWebbedComponent, WGStruggleWebDoAfterEvent>(OnStruggled);
        SubscribeLocalEvent<WGWebbedComponent, UnbuckledEvent>(OnUnbuckled);
        SubscribeLocalEvent<WGWebbedComponent, ComponentShutdown>(OnFreed);
    }

    /// <summary>A web comes down with its wall.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        var query = EntityQueryEnumerator<WGSpunWebComponent>();
        while (query.MoveNext(out var uid, out var web))
        {
            if (web.Wall is { } wall && (TerminatingOrDeleted(wall) || !Transform(wall).Anchored))
                QueueDel(uid);
        }
    }

    private void OnStartup(Entity<WGWebSpinnerComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGWebSpinnerComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnWebUp(Entity<WGWebSpinnerComponent> ent, ref WGWebUpActionEvent args)
    {
        if (args.Handled)
            return;

        var target = args.Target;
        if (!CanWeb(ent, target, out _) || !CanPay(ent))
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Time, new WGWebUpDoAfterEvent(), ent, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
        if (!args.Handled)
            return;

        _audio.PlayPvs(ent.Comp.Sound, ent);
        Tell("start", ent, target, PopupType.MediumCaution);
    }

    private void OnWebbedUp(Entity<WGWebSpinnerComponent> ent, ref WGWebUpDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target)
            return;

        args.Handled = true;
        if (!CanWeb(ent, target, out var spot) || !CanPay(ent) || !Bind(ent, target, spot.Value))
            return;

        Pay(ent);
        Tell("done", ent, target, PopupType.MediumCaution);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent):player} webbed {ToPrettyString(target):target} to {ToPrettyString(spot.Value.Bed ?? spot.Value.Wall)}");
    }

    /// <summary>One line each for the spinner, whoever is tied up and everyone who sees it.</summary>
    private void Tell(string stage, EntityUid user, EntityUid target, PopupType type)
    {
        _popup.PopupEntity(Loc.GetString($"wg-web-{stage}-self", ("target", target)), target, user);
        _popup.PopupEntity(Loc.GetString($"wg-web-{stage}-target", ("user", user)), target, target, type);
        _popup.PopupEntity(Loc.GetString($"wg-web-{stage}-others", ("user", user), ("target", target)), target,
            Filter.PvsExcept(target).RemovePlayerByAttachedEntity(user), true);
    }

    /// <summary>Whether someone can be tied up where they are; tells the spinner why not.</summary>
    private bool CanWeb(EntityUid user, EntityUid target, [NotNullWhen(true)] out Spot? spot)
    {
        spot = null;
        string? problem = null;
        if (!HasComp<MobStateComponent>(target) || !TryComp<BuckleComponent>(target, out var buckle) || HasComp<XenoNestedComponent>(target))
            problem = "wg-web-fail-target";
        else if (HasComp<WGWebbedComponent>(target))
            problem = "wg-web-fail-already";
        else if (_mobs.IsDead(target))
            problem = "wg-web-fail-dead";
        else if (buckle.BuckledTo is { } seat)
            spot = Comp<StrapComponent>(seat).Position == StrapPosition.Down ? new Spot(seat, default, default, default, default) : null;
        else if (!_standing.IsDown(target))
            problem = "wg-web-fail-standing";
        else
            spot = FindWall(target);

        if (problem == null && spot != null)
            return true;

        _popup.PopupEntity(Loc.GetString(problem ?? "wg-web-fail-place", ("target", target)), target, user, PopupType.SmallCaution);
        return false;
    }

    /// <summary>The nearest wall beside the tile someone lies on, with no web on this side yet.</summary>
    private Spot? FindWall(EntityUid target)
    {
        var xform = Transform(target);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var comp))
            return null;

        var tile = _map.TileIndicesFor(grid, comp, xform.Coordinates);
        var floor = _map.GridTileToLocal(grid, comp, tile);
        var from = _transform.WithEntityId(xform.Coordinates, grid).Position;
        Spot? best = null;
        var nearest = float.MaxValue;
        foreach (var toward in Sides)
        {
            var center = _map.GridTileToLocal(grid, comp, tile + toward.ToIntVec());
            var distance = Vector2.DistanceSquared(from, center.Position);
            if (distance >= nearest)
                continue;

            foreach (var wall in _map.GetAnchoredEntities(grid, comp, tile + toward.ToIntVec()))
            {
                if (!_tags.HasTag(wall, WallTag) || IsTaken(wall, floor))
                    continue;

                var side = toward.GetOpposite();
                best = new Spot(null, wall, side, center.Offset(side.ToVec() * WallOffset), floor);
                nearest = distance;
                break;
            }
        }

        return best;
    }

    private bool IsTaken(EntityUid wall, EntityCoordinates floor)
    {
        var query = EntityQueryEnumerator<WGSpunWebComponent>();
        while (query.MoveNext(out var web))
        {
            if (web.Wall == wall && web.Floor == floor)
                return true;
        }

        return false;
    }

    private bool Bind(Entity<WGWebSpinnerComponent> user, EntityUid target, Spot spot)
    {
        if (TryComp<PullableComponent>(target, out var pulled))
            _pulling.TryStopPull(target, pulled);

        EntityUid web;
        if (spot.Bed is { } bed)
        {
            web = SpawnAttachedTo(user.Comp.BedWeb, new EntityCoordinates(bed, Comp<StrapComponent>(bed).BuckleOffset));
        }
        else
        {
            web = SpawnAttachedTo(user.Comp.WallWeb, spot.At, rotation: spot.Side.ToAngle());
            if (!_buckle.TryBuckle(target, null, web, popup: false))
            {
                Del(web);
                return false;
            }
        }

        var silk = Comp<WGSpunWebComponent>(web);
        silk.Victim = target;
        silk.Wall = spot.Bed == null ? spot.Wall : null;
        silk.Floor = spot.Floor;
        EnsureComp<WGWebbedComponent>(target).Web = web;
        return true;
    }

    /// <summary>Whether the spinner has the food or the power for it; tells them if not.</summary>
    private bool CanPay(Entity<WGWebSpinnerComponent> ent)
    {
        string? problem = null;
        if (HasComp<WGPoweredSpinnerComponent>(ent))
        {
            if (!_chassis.TryGetCell(ent, out var cell) || cell.Value.Comp.CurrentCharge < ent.Comp.Charge)
                problem = "wg-spinner-no-power";
        }
        else if (TryComp<HungerComponent>(ent, out var hunger)
                 && _hunger.IsHungerBelowState(ent, HungerThreshold.Okay, _hunger.GetHunger(hunger) - ent.Comp.HungerCost, hunger))
        {
            problem = "sericulture-failure-hunger";
        }

        if (problem == null)
            return true;

        _popup.PopupEntity(Loc.GetString(problem), ent, ent, PopupType.SmallCaution);
        return false;
    }

    private void Pay(Entity<WGWebSpinnerComponent> ent)
    {
        if (HasComp<WGPoweredSpinnerComponent>(ent))
        {
            if (_chassis.TryGetCell(ent, out var cell))
                _battery.TryUseCharge(cell.Value, ent.Comp.Charge, cell.Value.Comp);
        }
        else if (TryComp<HungerComponent>(ent, out var hunger))
        {
            _hunger.ModifyHunger(ent, -ent.Comp.HungerCost, hunger);
        }
    }

    private void OnTouched(Entity<WGSpunWebComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        StartTearing(ent, args.User);
    }

    private void OnUnbuckle(Entity<WGWebbedComponent> ent, ref WGWebUnbuckleEvent args)
    {
        if (!TryComp<WGSpunWebComponent>(ent.Comp.Web, out var web))
            return;

        if (args.User != ent.Owner)
        {
            StartTearing((ent.Comp.Web, web), args.User);
            return;
        }

        var attempt = new WGStruggleAttemptEvent();
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled || _mobs.IsIncapacitated(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-web-struggle-weak"), ent, ent, PopupType.SmallCaution);
            return;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, web.StruggleTime, new WGStruggleWebDoAfterEvent(), ent)
        {
            RequireCanInteract = false,
            MultiplyDelay = false,
            BlockDuplicate = true,
            CancelDuplicate = false,
        });
        if (started)
            _popup.PopupEntity(Loc.GetString("wg-web-struggle", ("user", ent.Owner)), ent, PopupType.Small);
    }

    private void StartTearing(Entity<WGSpunWebComponent> web, EntityUid user)
    {
        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, web.Comp.TearTime, new WGTearWebDoAfterEvent(), web, target: web)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            BlockDuplicate = true,
            CancelDuplicate = false,
        });
        if (started)
            _popup.PopupEntity(Loc.GetString("wg-web-tear", ("user", user)), web, PopupType.Small);
    }

    private void OnTorn(Entity<WGSpunWebComponent> ent, ref WGTearWebDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        QueueDel(ent);
    }

    private void OnStruggled(Entity<WGWebbedComponent> ent, ref WGStruggleWebDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-web-struggled", ("user", ent.Owner)), ent, PopupType.Medium);
        QueueDel(ent.Comp.Web);
    }

    private void OnWebGone(Entity<WGSpunWebComponent> ent, ref EntityTerminatingEvent args)
    {
        Release(ent);
    }

    /// <summary>The bed broke, or something took them away.</summary>
    private void OnUnbuckled(Entity<WGWebbedComponent> ent, ref UnbuckledEvent args)
    {
        if (TryComp<WGSpunWebComponent>(ent.Comp.Web, out var web))
            Release((ent.Comp.Web, web));
    }

    private void OnFreed(Entity<WGWebbedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Comp.Web))
            QueueDel(ent.Comp.Web);
    }

    /// <summary>Lets go of whoever a web holds, and sets them down in front of the wall.</summary>
    private void Release(Entity<WGSpunWebComponent> web)
    {
        if (web.Comp.Victim is not { } victim)
            return;

        web.Comp.Victim = null;
        if (TerminatingOrDeleted(victim))
            return;

        RemComp<WGWebbedComponent>(victim);
        var floor = web.Comp.Floor;
        if (web.Comp.Wall == null || TerminatingOrDeleted(floor.EntityId))
            return;

        // Moving them off it unbuckles them. Someone who was taken elsewhere stays there.
        var xform = Transform(victim);
        if (xform.ParentUid == web.Owner || xform.Coordinates.TryDistance(EntityManager, Transform(web).Coordinates, out var distance) && distance < FreedRange)
            _transform.SetCoordinates(victim, xform, floor);
    }
}
