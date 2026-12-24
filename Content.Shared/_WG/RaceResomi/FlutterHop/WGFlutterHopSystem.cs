using System.Numerics;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Whitelist;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._WG.RaceResomi.FlutterHop;

/// <summary>
/// The flutter hop: two tiles the way the body faces, over furniture marked with <see cref="WGHopOverComponent"/> and
/// small gaps. The way is looked over before take-off and everything else stays solid in the air, so a hop reaches no
/// place that couldn't be walked or climbed to. It stays on the grid it began on. Predicted, and the server has the last
/// word on the landing.
/// </summary>
public sealed partial class WGFlutterHopSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CESharedZLevelsSystem _zLevels = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBroadphaseSystem _broadphase = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    /// <summary>How closely the way is looked over, in tiles.</summary>
    private const float Step = 0.1f;

    /// <summary>Steps in a row that have to be free before a body can land on the last of them.</summary>
    private const int Footing = 2;

    /// <summary>How much of a body may brush along a wall without flying into it, in tiles.</summary>
    private const float Slack = 0.06f;

    /// <summary>How much shorter than planned a flight is when something moved into its way, in tiles.</summary>
    private const float Shortfall = 0.4f;

    private readonly HashSet<Entity<FixturesComponent>> _near = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFlutterHopComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGFlutterHopComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGFlutterHopComponent, WGFlutterHopActionEvent>(OnAction);
        SubscribeLocalEvent<WGHoppingComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<WGHoppingComponent, StopThrowEvent>(OnLanded);
        SubscribeLocalEvent<WGHoppingComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnMapInit(Entity<WGFlutterHopComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGFlutterHopComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGFlutterHopComponent> ent, ref WGFlutterHopActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryHop(ent);
    }

    /// <summary>Hops the way the body faces, or tells it why it can't.</summary>
    public bool TryHop(Entity<WGFlutterHopComponent> ent)
    {
        if (HasComp<ThrownItemComponent>(ent) || HasComp<WGHoppingComponent>(ent))
            return false;

        var refusal = WhyNot(ent);
        var plan = default(HopPlan);
        if (refusal == null)
        {
            plan = Survey(ent, _transform.GetMapCoordinates(ent), _transform.GetWorldRotation(ent).ToWorldVec());
            refusal = plan.Refusal;
        }

        if (refusal != null)
        {
            _popup.PopupClient(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var before = CompOrNull<StaminaComponent>(ent)?.StaminaDamage ?? 0f;
        _stamina.TakeStaminaDamage(ent, ent.Comp.Stamina, source: ent, visual: false,
            damageLimit: CompOrNull<StaminaComponent>(ent)?.CritThreshold - 1f);
        _audio.PlayPredicted(ent.Comp.Sound, ent, ent);

        // Right in front of a wall there is no flight, only the tumble.
        if (plan.Distance < Step)
        {
            Tumble(ent);
            return true;
        }

        var hop = EnsureComp<WGHoppingComponent>(ent);
        hop.Start = _transform.GetMoverCoordinates(ent);
        hop.End = plan.End;
        hop.Paid = (CompOrNull<StaminaComponent>(ent)?.StaminaDamage ?? 0f) - before;
        hop.Distance = plan.Distance;
        hop.Clips = plan.Clips;
        Dirty(ent, hop);

        Refilter(ent);
        // A running start would carry it past the spot that was looked over.
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _throwing.TryThrow(ent, plan.Heading * plan.Distance, ent.Comp.Speed, pushbackRatio: 0f, recoil: false, playSound: false, doSpin: false);
        // A throw rises a little where there are levels, which on top of stairs is enough to reach the next one.
        if (HasComp<CEZPhysicsComponent>(ent))
            _zLevels.SetZVelocity(ent.Owner, 0f);

        if (!HasComp<ThrownItemComponent>(ent))
            Land((ent, hop));

        return true;
    }

    /// <summary>What keeps a body from hopping at all, or null.</summary>
    public string? WhyNot(Entity<WGFlutterHopComponent> ent)
    {
        if (!_mobState.IsAlive(ent) || !_blocker.CanConsciouslyPerformAction(ent) || HasComp<StunnedComponent>(ent))
            return "wg-resomi-hop-out";

        if (_standing.IsDown(ent) || HasComp<KnockedDownComponent>(ent))
            return "wg-resomi-hop-down";

        if (TryComp<CuffableComponent>(ent, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-resomi-hop-cuffed";

        if (TryComp<PullableComponent>(ent, out var pullable) && pullable.BeingPulled)
            return "wg-resomi-hop-grabbed";

        if (_buckle.IsBuckled(ent) || _containers.IsEntityInContainer(ent) || !_blocker.CanMove(ent))
            return "wg-resomi-hop-stuck";

        if (_gravity.IsWeightless(ent.Owner))
            return "wg-resomi-hop-weightless";

        // Someone carried, something dragged and a wielded weapon all fill a hand with a virtual item.
        foreach (var held in _hands.EnumerateHeld(ent))
        {
            if (HasComp<VirtualItemComponent>(held) || HasComp<WieldableComponent>(held))
                return "wg-resomi-hop-hands";
        }

        if (_inventory.TryGetSlotEntity(ent, "outerClothing", out var outer) && _whitelist.IsWhitelistPass(ent.Comp.Bulky, outer.Value))
            return "wg-resomi-hop-suit";

        return TryComp<StaminaComponent>(ent, out var stamina)
               && (stamina.Critical || _stamina.GetStaminaDamage(ent, stamina) + ent.Comp.Stamina >= stamina.CritThreshold)
            ? "wg-resomi-hop-winded"
            : null;
    }

    /// <summary>What lies ahead: where to land and how far off that is, and whether something solid is right behind it.</summary>
    private record struct HopPlan(EntityCoordinates End, Vector2 Heading, float Distance, bool Clips, string? Refusal);

    private enum Ground : byte
    {
        Clear,
        Low,
        Solid,
    }

    /// <summary>
    /// Looks along the way for the farthest spot to land on. The first solid thing ends it, and so does another grid. Low
    /// furniture and missing floor can be crossed but not landed on. A hole that leads to another level ends it as well.
    /// </summary>
    private HopPlan Survey(Entity<WGFlutterHopComponent> ent, MapCoordinates from, Vector2 heading)
    {
        if (!_map.TryFindGridAt(from, out var grid, out var gridComp)
            || !TryComp<PhysicsComponent>(ent, out var body) || !TryComp<FixturesComponent>(ent, out var fixtures))
            return new HopPlan(default, default, 0f, false, "wg-resomi-hop-nowhere");

        var levels = _map.TryGetMap(from.MapId, out var map) && (HasComp<CEZMapComponent>(map) || HasComp<CEZTransitMapComponent>(map));
        var best = 0f;
        var free = 0;
        var clips = false;
        var steps = (int) MathF.Round(ent.Comp.Distance / Step);
        for (var step = 1; step <= steps; step++)
        {
            var spot = new MapCoordinates(from.Position + heading * (step * Step), from.MapId);
            if (_map.TryFindGridAt(spot, out var other, out _) && other != grid)
                break;

            var ground = Look(ent, body, fixtures, spot);
            if (ground == Ground.Solid)
            {
                clips = true;
                break;
            }

            var floor = HasFloor((grid, gridComp), spot);
            if (!floor && levels)
                break;

            if (ground == Ground.Low || !floor)
            {
                free = 0;
                continue;
            }

            if (++free >= Footing)
                best = step * Step;
        }

        var end = _transform.ToCoordinates(grid, new MapCoordinates(from.Position + heading * best, from.MapId));
        return new HopPlan(end, heading, best, clips, clips || best >= ent.Comp.MinDistance ? null : "wg-resomi-hop-nowhere");
    }

    private bool HasFloor(Entity<MapGridComponent> grid, MapCoordinates spot)
    {
        return _map.TryGetTileRef(grid, grid.Comp, spot.Position, out var tile) && !tile.Tile.IsEmpty;
    }

    /// <summary>The worst thing a body would touch at a spot.</summary>
    private Ground Look(EntityUid uid, PhysicsComponent body, FixturesComponent fixtures, MapCoordinates spot)
    {
        var radius = 0f;
        var mask = 0;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            // Without a mask it is only there to be shot at, and may be wider than the body moves in.
            if (!fixture.Hard || fixture.CollisionMask == 0)
                continue;

            radius = MathF.Max(radius, fixture.Shape.Radius);
            mask |= fixture.CollisionMask;
        }

        // A climb takes these off the body for as long as it lasts.
        mask |= (int) CollisionGroup.MobMask;

        _near.Clear();
        _lookup.GetEntitiesInRange(spot, MathF.Max(radius - Slack, Slack), _near, LookupFlags.Dynamic | LookupFlags.Static);
        var worst = Ground.Clear;
        foreach (var other in _near)
        {
            if (other.Owner == uid || !TryComp<PhysicsComponent>(other, out var otherBody) || !otherBody.CanCollide
                || otherBody.BodyType == BodyType.KinematicController || !Blocks(other, mask, body.CollisionLayer))
                continue;

            if (!HasComp<WGHopOverComponent>(other))
                return Ground.Solid;

            worst = Ground.Low;
        }

        return worst;
    }

    private static bool Blocks(FixturesComponent other, int mask, int layer)
    {
        foreach (var fixture in other.Fixtures.Values)
        {
            if (fixture.Hard && ((fixture.CollisionLayer & mask) != 0 || (fixture.CollisionMask & layer) != 0))
                return true;
        }

        return false;
    }

    /// <summary>Only low furniture lets a hopping body by. A climb keeps feeling the table it is on, through a fixture that isn't hard.</summary>
    private void OnCollide(Entity<WGHoppingComponent> ent, ref PreventCollideEvent args)
    {
        if (args.OurFixture.Hard && HasComp<WGHopOverComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnState(Entity<WGHoppingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refilter(ent);
    }

    private void OnLanded(Entity<WGHoppingComponent> ent, ref StopThrowEvent args)
    {
        Land(ent);
    }

    /// <summary>
    /// Makes everything solid again and settles the body on the spot it was meant for, as a throw ends a little past or
    /// short of it and a ship moves on meanwhile. If it can stay nowhere it goes back, and pays nothing.
    /// </summary>
    private void Land(Entity<WGHoppingComponent> ent)
    {
        var hop = ent.Comp;
        RemComp<WGHoppingComponent>(ent);
        Refilter(ent);

        // Shut into something or sat down on the way: it isn't on the floor to be moved.
        if (!TryComp<WGFlutterHopComponent>(ent, out var wings) || _containers.IsEntityInContainer(ent) || _buckle.IsBuckled(ent)
            || !_transform.IsValid(hop.Start) || !_transform.IsValid(hop.End))
            return;

        var here = Transform(ent).Coordinates;
        var onGrid = Transform(ent).GridUid == hop.End.EntityId;
        var flown = onGrid && hop.Start.TryDistance(EntityManager, _transform, here, out var distance) ? distance : 0f;

        if (_net.IsClient)
        {
            if (flown >= hop.Distance)
                Settle(ent, hop.End);
            return;
        }

        var arrived = flown >= hop.Distance || (!onGrid || flown >= hop.Distance - Shortfall) && IsWayClear((ent, wings), hop);
        if (arrived && CanStay(ent, hop.End))
        {
            Settle(ent, hop.End);
            if (hop.Clips)
                Tumble((ent, wings));
            return;
        }

        // Something closed or rolled into the way, and it came down in front of that.
        if (onGrid && flown < hop.Distance && CanStay(ent, here))
        {
            _physics.SetLinearVelocity(ent, Vector2.Zero);
            Tumble((ent, wings));
            return;
        }

        Settle(ent, hop.Start);
        _stamina.TakeStaminaDamage(ent, -hop.Paid, visual: false);
        _actions.ClearCooldown(wings.ActionEntity);
        _popup.PopupEntity(Loc.GetString("wg-resomi-hop-back"), ent, ent);
    }

    /// <summary>Puts a body on a spot and stops it there, on the level that spot is on.</summary>
    private void Settle(EntityUid uid, EntityCoordinates spot)
    {
        var level = Transform(uid).MapUid;
        _transform.SetCoordinates(uid, spot);
        _physics.SetLinearVelocity(uid, Vector2.Zero);
        if (Transform(uid).MapUid == level || !HasComp<CEZPhysicsComponent>(uid))
            return;

        _zLevels.SetZVelocity(uid, 0f);
        _zLevels.SetZPosition(uid, 0f);
    }

    private void Tumble(Entity<WGFlutterHopComponent> ent)
    {
        if (_net.IsClient)
            return;

        _stun.TryKnockdown(ent, ent.Comp.TumbleTime, true);
        _popup.PopupEntity(Loc.GetString("wg-resomi-hop-clip"), ent, ent, PopupType.MediumCaution);
    }

    /// <summary>Whether the same hop could still be made from where it began.</summary>
    private bool IsWayClear(Entity<WGFlutterHopComponent> ent, WGHoppingComponent hop)
    {
        var from = _transform.ToMapCoordinates(hop.Start);
        var way = _transform.ToMapCoordinates(hop.End).Position - from.Position;
        return way.Length() >= Step && Survey(ent, from, Vector2.Normalize(way)) is { Refusal: null } plan
               && plan.Distance >= hop.Distance - Step * 0.5f;
    }

    private bool CanStay(EntityUid uid, EntityCoordinates coordinates)
    {
        var spot = _transform.ToMapCoordinates(coordinates);
        return _map.TryFindGridAt(spot, out var grid, out var gridComp) && HasFloor((grid, gridComp), spot)
               && TryComp<PhysicsComponent>(uid, out var body) && TryComp<FixturesComponent>(uid, out var fixtures)
               && Look(uid, body, fixtures, spot) == Ground.Clear;
    }

    /// <summary>Has the physics ask again what this body collides with.</summary>
    private void Refilter(EntityUid uid)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide || !TryComp<FixturesComponent>(uid, out var fixtures))
            return;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            _broadphase.Refilter(uid, fixture);
        }
    }
}
