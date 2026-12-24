using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.Components;
using Content.Server.Body.Systems;
using Content.Server.Tiles;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.ThrowMe;
using Content.Shared.ActionBlocker;
using Content.Shared.Chasm;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Rejuvenate;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.ThrowMe;

/// <summary>Where a throw would end, whether the way leads over open space, and whether there is a floor at the end.</summary>
public readonly record struct WGOniFlightPlan(MapCoordinates End, bool Open, bool Floor);

/// <summary>
/// A friend in the air. The way is settled before they leave: over tables, railings and people, short of walls, windows
/// and closed doors, and onto a floor with room to stand. Where there is no floor they go on until something stops them.
/// </summary>
public sealed partial class WGOniFlightSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;

    /// <summary>Half the width of the lane that has to be clear, and how far short of a wall a body stops, in tiles.</summary>
    private const float LaneWidth = 0.3f;
    private const float WallGap = 0.45f;

    /// <summary>The steps in which the floor along the way is looked at, in tiles.</summary>
    private const float Step = 0.25f;

    /// <summary>A throw shorter than this isn't one.</summary>
    private const float Shortest = 1f;

    /// <summary>Someone who came down this near to their spot, with nothing in between, is put on it. In tiles.</summary>
    private const float Near = 2f;

    /// <summary>What a body flies over: tables, railings and whatever else is no higher.</summary>
    private const int Low = (int) (CollisionGroup.MidImpassable | CollisionGroup.LowImpassable);

    /// <summary>How long a guard raised for someone on landing holds by itself.</summary>
    private static readonly TimeSpan GuardTime = TimeSpan.FromSeconds(1);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniFlownComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGOniFlownComponent, RejuvenateEvent>(OnRejuvenate);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGOniFlownComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Flying)
            {
                if (now >= comp.Lands || !HasComp<ThrownItemComponent>(uid))
                    Land((uid, comp), now);

                continue;
            }

            if (comp.GuardUntil is { } until && now >= until)
            {
                comp.GuardUntil = null;
                _melee.LowerGuard(uid);
            }

            if (now >= comp.Rested && now >= comp.DizzyUntil && comp.GuardUntil == null)
                RemComp<WGOniFlownComponent>(uid);
        }
    }

    /// <summary>Whether someone flew a moment ago and has to wait.</summary>
    public bool IsTired(EntityUid uid)
    {
        return TryComp<WGOniFlownComponent>(uid, out var flown) && (flown.Flying || _timing.CurTime < flown.Rested);
    }

    /// <summary>Whether someone wears a sealed suit and breathes from a tank.</summary>
    public bool IsSealed(EntityUid uid)
    {
        return _internals.AreInternalsWorking(uid) && IsTight("head") && IsTight("outerClothing");

        bool IsTight(string slot)
        {
            return _inventory.TryGetSlotEntity(uid, slot, out var worn) && HasComp<PressureProtectionComponent>(worn);
        }
    }

    #region The way

    /// <summary>Works out where a friend thrown from here toward there ends up. False when there is no room for it.</summary>
    public bool TryPlan(EntityUid thrower, EntityUid friend, MapCoordinates from, MapCoordinates aim, float range, [NotNullWhen(true)] out WGOniFlightPlan? plan)
    {
        plan = null;
        var way = aim.Position - from.Position;
        var length = way.Length();
        if (from.MapId != aim.MapId || length < Shortest)
            return false;

        way /= length;
        length = Clear(thrower, friend, from, way, MathF.Min(length, range));

        // The first stretch without a floor, seen from the thrower.
        var gap = float.MaxValue;
        for (var at = Step; at <= length; at += Step)
        {
            if (TryGetFloor(new MapCoordinates(from.Position + way * at, from.MapId), out _))
                continue;

            gap = at;
            break;
        }

        for (var at = length; at >= Shortest; at -= Step)
        {
            var spot = new MapCoordinates(from.Position + way * at, from.MapId);
            if (!TryGetFloor(spot, out var tile))
            {
                // Nothing to land on at the far end. Backing off from a full floor into a gap is no landing at all.
                if (at < length)
                    return false;

                plan = new WGOniFlightPlan(spot, true, false);
                return true;
            }

            if (!HasRoom(tile))
                continue;

            var pull = HasGravity(tile.GridUid, from.MapId);
            plan = new WGOniFlightPlan(spot, gap < at || !pull, pull);
            return true;
        }

        return false;
    }

    /// <summary>How far a body can fly this way before something as high as a door or a wall.</summary>
    private float Clear(EntityUid thrower, EntityUid friend, MapCoordinates from, Vector2 way, float length)
    {
        var clear = length;
        var side = new Vector2(-way.Y, way.X) * LaneWidth;
        foreach (var offset in new[] { Vector2.Zero, side, -side })
        {
            var ray = new CollisionRay(from.Position + offset, way, (int) CollisionGroup.FlyingMobMask);
            // Asked for one hit, the engine gives the first it comes across, not the nearest. So all of them are looked at.
            foreach (var hit in _physics.IntersectRay(from.MapId, ray, length + WallGap, friend, returnOnFirstHit: false))
            {
                if (hit.HitEntity != thrower)
                    clear = MathF.Min(clear, MathF.Max(0f, hit.Distance - WallGap));
            }
        }

        return clear;
    }

    private bool TryGetFloor(MapCoordinates spot, out TileRef tile)
    {
        tile = default;
        return _map.TryFindGridAt(spot, out var uid, out var grid) && _map.TryGetTileRef(uid, grid, spot.Position, out tile)
               && !tile.Tile.IsEmpty && !_turf.IsSpace(tile);
    }

    /// <summary>Whether someone can come down on a tile: nothing fills it, burns on it or opens under it.</summary>
    private bool HasRoom(TileRef tile)
    {
        if (!TryComp<MapGridComponent>(tile.GridUid, out var grid) || _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
            return false;

        foreach (var uid in _map.GetAnchoredEntities((tile.GridUid, grid), tile.GridIndices))
        {
            if (HasComp<ChasmComponent>(uid) || HasComp<TileEntityEffectComponent>(uid))
                return false;
        }

        return true;
    }

    private bool HasGravity(EntityUid grid, MapId map)
    {
        return TryComp<GravityComponent>(grid, out var own) && own.Enabled
               || _map.TryGetMap(map, out var ground) && TryComp<GravityComponent>(ground, out var pull) && pull.Enabled;
    }

    #endregion

    #region The flight

    /// <summary>Sends a friend off along a way that was worked out just now.</summary>
    public void Launch(EntityUid thrower, EntityUid friend, WGOniFlightPlan plan, WGOniThrowerComponent rules)
    {
        var way = plan.End.Position - _transform.GetMapCoordinates(friend).Position;
        var length = way.Length();
        if (length < 0.01f)
            return;

        var now = _timing.CurTime;
        var flown = EnsureComp<WGOniFlownComponent>(friend);
        flown.Flying = true;
        flown.Dizzy = rules.Dizzy;
        flown.Rested = now + rules.Rest;
        flown.Lands = now + TimeSpan.FromSeconds(length / rules.Speed + 0.1f);
        flown.Spot = plan.Floor && _map.TryFindGridAt(plan.End, out var grid, out _) ? _transform.ToCoordinates(grid, plan.End) : null;
        Duck(friend, flown);
        Dirty(friend, flown);
        _blocker.UpdateCanMove(friend);
        _throwing.TryThrow(friend, way, rules.Speed, thrower, pushbackRatio: 0f, recoil: false, doSpin: false);
        _adminLog.Add(LogType.Throw, LogImpact.Medium,
            $"{ToPrettyString(thrower):player} threw {ToPrettyString(friend):target}, who agreed to it, {length:F1} tiles{(plan.Floor ? string.Empty : " into open space")}");
    }

    /// <summary>Has a body pass over whatever is no higher than a table. Walls, windows and doors stop it all the same.</summary>
    private void Duck(EntityUid uid, WGOniFlownComponent flown)
    {
        if (!TryComp<FixturesComponent>(uid, out var fixtures))
            return;

        foreach (var (id, fixture) in fixtures.Fixtures)
        {
            var low = fixture.CollisionMask & Low;
            if (low == 0 || !flown.Masks.TryAdd(id, low))
                continue;

            _physics.RemoveCollisionMask(uid, id, fixture, low, manager: fixtures);
        }
    }

    private void Rise(EntityUid uid, WGOniFlownComponent flown)
    {
        if (flown.Masks.Count > 0 && TryComp<FixturesComponent>(uid, out var fixtures))
        {
            foreach (var (id, low) in flown.Masks)
            {
                if (fixtures.Fixtures.TryGetValue(id, out var fixture))
                    _physics.AddCollisionMask(uid, id, fixture, low, manager: fixtures);
            }
        }

        flown.Masks.Clear();
    }

    private void Land(Entity<WGOniFlownComponent> ent, TimeSpan now)
    {
        ent.Comp.Flying = false;
        ent.Comp.DizzyUntil = now + ent.Comp.Dizzy;
        Rise(ent, ent.Comp);
        Dirty(ent);
        _blocker.UpdateCanMove(ent);
        if (ent.Comp.Spot is not { } spot || !spot.IsValid(EntityManager) || _containers.IsEntityInContainer(ent))
            return;

        var here = _transform.GetMapCoordinates(ent);
        var end = _transform.ToMapCoordinates(spot);
        if (here.MapId != end.MapId)
            return;

        // Whoever slid past or came down beside their spot is put on it. Whoever was stopped on the way, or is beyond a wall
        // from it, stays where they are.
        if ((here.Position - end.Position).Length() <= Near && IsOpen(ent, here, end))
            _transform.SetCoordinates(ent, spot);

        _physics.SetLinearVelocity(ent, Vector2.Zero);
        if (_combat.IsInCombatMode(ent) && TryComp<WGMeleeCombatantComponent>(ent, out var fighter) && _melee.TryRaiseGuard((ent.Owner, fighter), parry: false))
            ent.Comp.GuardUntil = now + GuardTime;
    }

    /// <summary>Whether nothing as high as a door or a wall is between two spots.</summary>
    private bool IsOpen(EntityUid uid, MapCoordinates from, MapCoordinates to)
    {
        var way = to.Position - from.Position;
        var length = way.Length();
        return length < 0.01f
               || !_physics.IntersectRay(from.MapId, new CollisionRay(from.Position, way / length, (int) CollisionGroup.FlyingMobMask), length, uid).Any();
    }

    private void OnShutdown(Entity<WGOniFlownComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        Rise(ent, ent.Comp);
        if (!ent.Comp.Flying)
            return;

        ent.Comp.Flying = false;
        _blocker.UpdateCanMove(ent);
    }

    private void OnRejuvenate(Entity<WGOniFlownComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Rested = TimeSpan.Zero;
    }

    #endregion
}
