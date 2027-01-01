using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared._WG.RaceArachnid.SignalThreads;
using Content.Shared._WG.Stealth;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Localizations;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceArachnid.SignalThreads;

/// <summary>
/// Webs on the floor that slow whoever walks into them. Their weaver, standing still on the same ship or ground, feels
/// that something touched one and which web it was, and never who or what.
/// </summary>
public sealed partial class WGSignalWebSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGSilkSystem _silk = default!;
    [Dependency] private WGSilkWebSystem _webs = default!;

    /// <summary>How close to the middle of the tile someone else has to be to have it under their feet.</summary>
    private const float FeetRange = 0.6f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSignalThreadsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSignalThreadsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSignalThreadsComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<WGSignalThreadsComponent, WGLaySignalWebEvent>(OnLay);
        SubscribeLocalEvent<WGSignalThreadsComponent, WGSignalWebDoAfterEvent>(OnLaid);
        SubscribeLocalEvent<WGSignalWebComponent, StartCollideEvent>(OnTouched);
        SubscribeLocalEvent<WGSignalWebComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<WGSignalThreadsComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.LastMoved = _timing.CurTime;
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGSignalThreadsComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnMove(Entity<WGSignalThreadsComponent> ent, ref MoveEvent args)
    {
        // Turning on the spot is still standing still. A ship that flies doesn't move who stands on it.
        if (args.OldPosition.EntityId != args.NewPosition.EntityId
            || !args.OldPosition.Position.EqualsApprox(args.NewPosition.Position, 0.001))
            ent.Comp.LastMoved = _timing.CurTime;
    }

    #region Laying one

    private void OnLay(Entity<WGSignalThreadsComponent> ent, ref WGLaySignalWebEvent args)
    {
        if (!args.Handled)
            args.Handled = TryLay(ent);
    }

    /// <summary>Starts a web on the floor underfoot, or tells the weaver why it can't.</summary>
    public bool TryLay(Entity<WGSignalThreadsComponent> ent)
    {
        if (!_silk.CanAct(ent))
            return false;

        if (Refusal(ent, out _, out _) is { } refusal)
        {
            _silk.Tell(ent, refusal);
            return false;
        }

        return _silk.HasSilk(ent, ent.Comp.SilkCost)
               && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.LayTime, new WGSignalWebDoAfterEvent(), ent)
               {
                   BreakOnMove = true,
                   BreakOnDamage = true,
                   NeedHand = true,
               });
    }

    private void OnLaid(Entity<WGSignalThreadsComponent> ent, ref WGSignalWebDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_silk.CanAct(ent))
            return;

        // Asked again: someone may have stepped here, or laid one, in the meantime.
        if (Refusal(ent, out var grid, out var tile) is { } refusal)
        {
            _silk.Tell(ent, refusal);
            return;
        }

        if (!_silk.TrySpend(ent, ent.Comp.SilkCost))
            return;

        var web = SpawnAttachedTo(ent.Comp.Web, _silk.CenterOf(grid, tile));
        var moved = _webs.Claim((web, Comp<WGSilkWebComponent>(web)), ent);
        _silk.Tell(ent, moved ? "wg-signal-web-laid-moved" : "wg-signal-web-laid");
    }

    /// <summary>Why no web can be laid underfoot, or null if one can.</summary>
    private string? Refusal(EntityUid uid, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp)
            || _containers.IsEntityInContainer(uid))
            return "wg-signal-web-no-floor";

        grid = (gridUid, gridComp);
        tile = _maps.TileIndicesFor(grid, xform.Coordinates);
        if (!_maps.TryGetTileRef(gridUid, gridComp, tile, out var turf) || turf.Tile.IsEmpty || _turf.IsSpace(turf))
            return "wg-signal-web-no-floor";

        if (_webs.HasWeb(grid, tile))
            return "wg-arachnid-refuse-web";

        foreach (var anchored in _maps.GetAnchoredEntities(grid, tile))
        {
            if (HasComp<DoorComponent>(anchored))
                return "wg-signal-web-door";
        }

        if (_turf.IsTileBlocked(turf, CollisionGroup.Impassable))
            return "wg-signal-web-no-floor";

        return _silk.SomeoneAt(grid, tile, FeetRange, uid) != null ? "wg-signal-web-someone" : null;
    }

    #endregion

    #region Feeling one

    private void OnTouched(Entity<WGSignalWebComponent> ent, ref StartCollideEvent args)
    {
        TrySignal(ent, args.OtherEntity);
    }

    /// <summary>
    /// Tells a web's weaver that something touched it. Nothing comes of the weaver's own steps, of a pet of theirs, or
    /// of a cloaked body.
    /// </summary>
    public bool TrySignal(Entity<WGSignalWebComponent> ent, EntityUid other)
    {
        if (_timing.CurTime < ent.Comp.NextSignal
            || !HasComp<MobStateComponent>(other)
            || !TryComp<WGSilkWebComponent>(ent, out var silk)
            || _webs.IsWeaver((ent, silk), other)
            || _webs.BodyOf((ent, silk)) is not { } body
            || body == other
            || !TryComp<WGSignalThreadsComponent>(body, out var threads)
            || !CanFeel((body, threads), ent, out var way)
            || _cloaks.IsCloaked(other)
            || IsPetOf(other, body))
            return false;

        ent.Comp.NextSignal = _timing.CurTime + ent.Comp.Cooldown;

        _popup.PopupEntity(way.Length() < 1f
                ? Loc.GetString("wg-signal-web-touched-here")
                : Loc.GetString("wg-signal-web-touched",
                    ("direction", ContentLocalizationManager.FormatDirection(way.GetDir()).ToLowerInvariant()),
                    ("distance", (int) MathF.Round(way.Length()))),
            body, body, PopupType.Medium);
        return true;
    }

    /// <summary>
    /// Whether a weaver would feel a web stir now: alive, awake, still, and close enough on the same ship or ground.
    /// <paramref name="way"/> leads from the weaver to the web.
    /// </summary>
    public bool CanFeel(Entity<WGSignalThreadsComponent> ent, EntityUid web, out Vector2 way)
    {
        way = default;
        if (TerminatingOrDeleted(ent) || !_mobState.IsAlive(ent) || HasComp<SleepingComponent>(ent)
            || _timing.CurTime < ent.Comp.LastMoved + ent.Comp.StillTime
            || _containers.IsEntityInContainer(ent))
            return false;

        var own = Transform(ent);
        var there = Transform(web);
        if (own.GridUid is not { } grid || there.GridUid != grid || there.ParentUid != grid)
            return false;

        // Sitting in a chair is standing still. Riding something that moves, or being carried, isn't.
        var at = own.LocalPosition;
        if (own.ParentUid != grid)
        {
            var seat = Transform(own.ParentUid);
            if (!seat.Anchored || seat.ParentUid != grid)
                return false;

            at = seat.LocalPosition;
        }

        way = there.LocalPosition - at;
        return way.Length() <= ent.Comp.Range;
    }

    /// <summary>Whether a creature nobody plays is this body's friend: it follows them, was raised or tamed by them.</summary>
    private bool IsPetOf(EntityUid pet, EntityUid body)
    {
        if (HasComp<ActorComponent>(pet))
            return false;

        return _factions.IsIgnored(pet, body)
               || TryComp<MobTameComponent>(pet, out var tame) && tame.Fed.TryGetValue(body, out var until) && _timing.CurTime < until
               || TryComp<HTNComponent>(pet, out var htn)
               && htn.Blackboard.TryGetValue<EntityCoordinates>(NPCBlackboard.FollowTarget, out var leader, EntityManager)
               && leader.EntityId == body;
    }

    #endregion

    /// <summary>Only the weaver learns whose web it is.</summary>
    private void OnExamined(Entity<WGSignalWebComponent> ent, ref ExaminedEvent args)
    {
        if (TryComp<WGSilkWebComponent>(ent, out var silk) && _webs.IsWeaver((ent, silk), args.Examiner))
            args.PushMarkup(Loc.GetString("wg-signal-web-examine-own"));
    }
}
