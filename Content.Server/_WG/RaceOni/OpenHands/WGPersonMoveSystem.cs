using System.Numerics;
using Content.Server.Tiles;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.Ring;
using Content.Shared.Chasm;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.OpenHands;

/// <summary>Raised on someone whom an Oni's move puts somewhere else or on the floor.</summary>
[ByRefEvent]
public readonly record struct WGPersonMovedEvent(EntityUid By);

/// <summary>
/// Puts people somewhere else, for every move of an Oni's that does. Where someone stops is settled before they leave their
/// spot: short of anything solid, and never off a deck, into a chasm or onto lava. The wait before anyone can do it to them
/// again is on the one who was moved.
/// </summary>
public sealed partial class WGPersonMoveSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGMoveRulesSystem _rules = default!;
    [Dependency] private WGOniRingRulesSystem _ring = default!;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>How long nobody can move the same person again.</summary>
    public static readonly TimeSpan Mercy = TimeSpan.FromSeconds(6);

    /// <summary>Half the width of the lane that has to be clear, and how far short of a wall a body stops, in tiles.</summary>
    private const float LaneWidth = 0.3f;
    private const float WallGap = 0.45f;

    /// <summary>The steps in which the floor along the way is looked at, in tiles.</summary>
    private const float Step = 0.25f;

    /// <summary>A way shorter than this leaves them where they are.</summary>
    private const float Shortest = 0.3f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMovedAsideComponent, RejuvenateEvent>(OnRejuvenate);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMovedAsideComponent>();
        while (query.MoveNext(out var uid, out var moved))
        {
            if (moved.From != null && (now >= moved.Lands || !HasComp<ThrownItemComponent>(uid)))
                Land((uid, moved));

            if (moved.From == null && now >= moved.Until)
                RemCompDeferred<WGMovedAsideComponent>(uid);
        }
    }

    /// <summary>Notes that someone was just put somewhere else.</summary>
    public void Spare(EntityUid uid, EntityUid by, bool caught = false)
    {
        var moved = EnsureComp<WGMovedAsideComponent>(uid);
        moved.Until = _timing.CurTime + Mercy;
        moved.By = by;
        moved.CaughtBy = caught ? by : null;
        Dirty(uid, moved);
        Tell(uid, by);
    }

    /// <summary>Lets others know whose doing it is that someone was moved or taken off their feet.</summary>
    public void Tell(EntityUid uid, EntityUid by)
    {
        var ev = new WGPersonMovedEvent(by);
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>
    /// Sends someone off, as far as there is room. With a <paramref name="down"/> time they land on their back, without
    /// one they stay on their feet. <paramref name="thrown"/> is for the throw that follows a catch.
    /// </summary>
    public bool TrySend(EntityUid by, EntityUid target, Vector2 way, float distance, float speed, TimeSpan? down = null, float wallDamage = 0f,
        bool thrown = false)
    {
        if (!_rules.CanMove(by, target, thrown) || way.LengthSquared() < 0.0001f)
            return false;

        way = Vector2.Normalize(way);
        var here = _transform.GetMapCoordinates(target);
        var length = Room(target, here, way, distance, out var wall);
        if (TryComp<PullableComponent>(target, out var pullable) && pullable.Puller != null)
            _pulling.TryStopPull(target, pullable);

        Spare(target, by);
        var moved = Comp<WGMovedAsideComponent>(target);
        moved.WallDamage = wall && !_ring.AreOpponents(by, target) ? wallDamage : 0f;
        moved.From = _transform.GetMoverCoordinates(target);
        moved.Spot = _transform.ToCoordinates(moved.From.Value.EntityId, new MapCoordinates(here.Position + way * length, here.MapId));
        moved.Lands = _timing.CurTime + TimeSpan.FromSeconds(length / speed + 0.1f);
        if (down is { } time)
            _stun.TryKnockdown(target, time, true);

        if (length < Shortest)
        {
            moved.Spot = moved.From.Value;
            Land((target, moved));
            return true;
        }

        _throwing.TryThrow(target, way * length, speed, by, pushbackRatio: 0f, recoil: false, playSound: down != null, doSpin: false);
        return true;
    }

    /// <summary>
    /// How far a body can go from here before something solid, a drop or a burning floor, and whether it is something
    /// solid that stops it.
    /// </summary>
    public float Room(EntityUid target, MapCoordinates from, Vector2 way, float distance, out bool wall)
    {
        wall = false;
        var room = distance;
        var side = new Vector2(-way.Y, way.X) * LaneWidth;
        foreach (var offset in new[] { Vector2.Zero, side, -side })
        {
            var ray = new CollisionRay(from.Position + offset, way, (int) CollisionGroup.MobMask);
            // Asked for one hit, the engine gives the first it comes across, not the nearest. So all of them are looked at.
            foreach (var hit in _physics.IntersectRay(from.MapId, ray, distance + WallGap, target, returnOnFirstHit: false))
            {
                var free = MathF.Max(0f, hit.Distance - WallGap);
                if (free >= room)
                    continue;

                room = free;
                wall = true;
            }
        }

        if (Transform(target).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var tiles))
            return room;

        for (var at = Step; at < room + Step; at += Step)
        {
            var reach = MathF.Min(at, room);
            if (IsFloor((grid, tiles), new MapCoordinates(from.Position + way * reach, from.MapId)))
                continue;

            wall = false;
            return MathF.Max(0f, reach - Step - WallGap);
        }

        return room;
    }

    /// <summary>Whether a spot is floor to land on: a tile that isn't open to space, with no chasm and nothing that burns.</summary>
    private bool IsFloor(Entity<MapGridComponent> grid, MapCoordinates spot)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, spot.Position, out var tile) || tile.Tile.IsEmpty || _turf.IsSpace(tile))
            return false;

        foreach (var uid in _map.GetAnchoredEntities(grid, tile.GridIndices))
        {
            if (HasComp<ChasmComponent>(uid) || HasComp<TileEntityEffectComponent>(uid))
                return false;
        }

        return true;
    }

    /// <summary>Whether a body has floor to stand on at a spot, and nothing solid between here and there.</summary>
    public bool IsClear(EntityUid target, MapCoordinates from, MapCoordinates to)
    {
        var way = to.Position - from.Position;
        var distance = way.Length();
        return from.MapId == to.MapId && (distance < 0.05f || Room(target, from, way / distance, distance, out _) >= distance - 0.01f);
    }

    /// <summary>Ends someone's way: whoever slid past their spot is put back on it, and something solid hurts.</summary>
    private void Land(Entity<WGMovedAsideComponent> ent)
    {
        if (ent.Comp.From is not { } from)
            return;

        ent.Comp.From = null;
        if (TerminatingOrDeleted(ent) || !ent.Comp.Spot.IsValid(EntityManager))
            return;

        var spot = _transform.ToMapCoordinates(ent.Comp.Spot);
        var start = _transform.ToMapCoordinates(from);
        var here = _transform.GetMapCoordinates(ent);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        // Only ever back to a spot whose way was clear, and never forward past whoever they ran into.
        if (here.MapId == spot.MapId && (here.Position - start.Position).Length() > (spot.Position - start.Position).Length())
            _transform.SetCoordinates(ent, ent.Comp.Spot);

        if (ent.Comp.WallDamage <= 0f)
            return;

        var hurt = new DamageSpecifier(_proto.Index(Blunt), FixedPoint2.New(ent.Comp.WallDamage));
        _damage.TryChangeDamage(ent.Owner, hurt, origin: Exists(ent.Comp.By) ? ent.Comp.By : null);
        _popup.PopupEntity(Loc.GetString("wg-oni-throw-wall", ("target", Identity.Entity(ent, EntityManager))), ent, PopupType.MediumCaution);
    }

    private void OnRejuvenate(Entity<WGMovedAsideComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Until = TimeSpan.Zero;
        Dirty(ent);
    }
}
