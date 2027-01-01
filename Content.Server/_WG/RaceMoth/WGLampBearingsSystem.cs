using System.Linq;
using System.Numerics;
using Content.Server._WG.Bonfires;
using Content.Server.Light.Components;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.RaceMoth;
using Content.Shared._WG.Species;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceMoth;

/// <summary>
/// A moth keeps still and feels where lamps, flares and fires burn. It is one look around, taken once and never kept up
/// to date, so nothing that moves can be followed. A light counts only where it is fixed or lies on the ground: one that
/// is carried, worn, stowed or part of a gun or a body is left out.
/// </summary>
public sealed partial class WGLampBearingsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMothBodySystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLampBearingsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGLampBearingsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGLampBearingsComponent, WGLampBearingsActionEvent>(OnAction);
        SubscribeLocalEvent<WGLampBearingsComponent, WGLampBearingsDoAfterEvent>(OnSettled);
        SubscribeLocalEvent<WGLampBearingsComponent, WGFlashDurationEvent>(OnFlashDuration);
        SubscribeLocalEvent<WGLampBearingsComponent, AfterFlashedEvent>(OnFlashed);
    }

    private void OnMapInit(Entity<WGLampBearingsComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGLampBearingsComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGLampBearingsComponent> ent, ref WGLampBearingsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TrySettle(ent);
    }

    /// <summary>Starts keeping still, or says why not.</summary>
    public bool TrySettle(Entity<WGLampBearingsComponent> ent)
    {
        if (Refusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGLampBearingsDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-lamp-bearings-start"), ent, ent);
        return true;
    }

    private void OnSettled(Entity<WGLampBearingsComponent> ent, ref WGLampBearingsDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || Refusal(ent) != null || Transform(ent).GridUid is not { } ground)
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        ent.Comp.NextUse = now + ent.Comp.Wait;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Wait);

        var (near, far) = Feel(ent);
        if (near.Count == 0 && far.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-lamp-bearings-none"), ent, ent);
            return;
        }

        ent.Comp.LookingUntil = now + ent.Comp.Duration;
        _popup.PopupEntity(Loc.GetString("wg-lamp-bearings-found"), ent, ent);
        if (TryComp<ActorComponent>(ent, out var actor))
            RaiseNetworkEvent(new WGLampGlowsEvent(GetNetEntity(ground), near, far, ent.Comp.Duration), actor.PlayerSession);
    }

    private string? Refusal(Entity<WGLampBearingsComponent> ent)
    {
        if (_body.Refusal(ent) is { } refusal)
            return refusal;

        if (TryComp<BlindableComponent>(ent, out var eyes) && eyes.IsBlind)
            return "wg-lamp-bearings-blind";

        if (!HasComp<MapGridComponent>(Transform(ent).GridUid) || TryComp<CEZFlyerComponent>(ent, out var wings) && wings.Active)
            return "wg-lamp-bearings-no-ground";

        return _timing.CurTime < ent.Comp.NextUse ? "wg-lamp-bearings-too-soon" : null;
    }

    /// <summary>
    /// The lights in reach: the tiles of those near by, and the directions of the rest. Only lights on the moth's own
    /// grid count, and those on the bare ground of a world it stands on, so another ship's lamps never give it away.
    /// </summary>
    public (List<Vector2i> Near, List<byte> Far) Feel(Entity<WGLampBearingsComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return (new List<Vector2i>(), new List<byte>());

        var here = _transform.GetMapCoordinates(ent, xform);
        var world = HasComp<MapGridComponent>(xform.MapUid) ? xform.MapUid : null;
        var toGrid = _transform.GetInvWorldMatrix(gridUid);
        var origin = Vector2.Transform(here.Position, toGrid);
        var near = new Dictionary<Vector2i, float>();
        var far = new HashSet<byte>();

        void Add<T>(Func<T, bool> lit) where T : IComponent
        {
            // Over the lights there are, not over everything that stands within thirty tiles.
            var lights = EntityQueryEnumerator<T, TransformComponent>();
            while (lights.MoveNext(out var uid, out var light, out var spot))
            {
                if (spot.MapID != here.MapId || !lit(light) || !IsSetDown(uid, spot.ParentUid, gridUid, world))
                    continue;

                var offset = Vector2.Transform(_transform.GetWorldPosition(spot), toGrid) - origin;
                var distance = offset.Length();
                if (distance > ent.Comp.Reach)
                    continue;

                if (distance > ent.Comp.NearReach)
                {
                    far.Add(WGLampGlowsEvent.DirectionTo(offset));
                    continue;
                }

                var tile = _map.TileIndicesFor(gridUid, grid, new EntityCoordinates(gridUid, origin + offset));
                near[tile] = near.TryGetValue(tile, out var known) ? MathF.Min(known, distance) : distance;
            }
        }

        Add<PoweredLightComponent>(lamp => lamp.CurrentLit);
        Add<HandheldLightComponent>(lamp => lamp.Activated);
        Add<ExpendableLightComponent>(flare => flare.Activated);
        Add<WGBonfireFuelComponent>(fire => fire.Lit);

        var spots = near.OrderBy(tile => tile.Value).Take(ent.Comp.MaxNear).Select(tile => tile.Key).ToList();
        return (spots, far.Order().ToList());
    }

    /// <summary>
    /// Whether a light stands or lies by itself on the moth's own grid or on the world's ground. Anything held, worn or
    /// stowed has a holder for a parent, and one that is dragged along goes where someone goes.
    /// </summary>
    private bool IsSetDown(EntityUid light, EntityUid parent, EntityUid grid, EntityUid? world)
    {
        return (parent == grid || world != null && parent == world)
               && !HasComp<MobStateComponent>(light)
               && !HasComp<GunComponent>(light)
               && !(TryComp<PullableComponent>(light, out var pull) && pull.BeingPulled);
    }

    private bool IsLooking(Entity<WGLampBearingsComponent> ent)
    {
        return _timing.CurTime < ent.Comp.LookingUntil;
    }

    private void OnFlashDuration(Entity<WGLampBearingsComponent> ent, ref WGFlashDurationEvent args)
    {
        if (IsLooking(ent))
            args.Duration *= ent.Comp.FlashMultiplier;
    }

    private void OnFlashed(Entity<WGLampBearingsComponent> ent, ref AfterFlashedEvent args)
    {
        // The event also reaches the one who used the flash.
        if (args.Target == ent.Owner && IsLooking(ent))
            _popup.PopupEntity(Loc.GetString("wg-lamp-bearings-flashed"), ent, ent, PopupType.MediumCaution);
    }
}
