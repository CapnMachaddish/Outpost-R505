using Content.Server._WG.Caverns;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.RaceChitinid;
using Content.Shared.Burial.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Explosion;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.RaceChitinid.DigIn;

/// <summary>Everything that ends a burrow. Whoever is in it always comes out whole, on the nearest clear ground.</summary>
public sealed partial class WGBurrowSystem
{
    /// <summary>How many tiles out clear ground is looked for, as far as for a mob under a landing hull.</summary>
    private const int Reach = 48;

    private static readonly Vector2i[] Steps = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    private void InitializeOpening()
    {
        SubscribeLocalEvent<WGBurrowComponent, InteractUsingEvent>(OnShovel);
        SubscribeLocalEvent<WGBurrowComponent, WGOpenBurrowDoAfterEvent>(OnShovelled);
        SubscribeLocalEvent<WGBurrowComponent, DamageChangedEvent>(OnBlow);
        SubscribeLocalEvent<WGBurrowComponent, BeforeExplodeEvent>(OnExplode);
        SubscribeLocalEvent<WGBurrowComponent, AnchorStateChangedEvent>(OnLoosened);
        SubscribeLocalEvent<WGBurrowComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<WGBurrowComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ShuttleFlattenEvent>(OnHullLanded);
    }

    private void OnShovel(Entity<WGBurrowComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || HasComp<WGInBurrowComponent>(args.User)
            || !HasComp<ShovelComponent>(args.Used) && !_tools.HasQuality(args.Used, WGCavernDigSystem.DiggingQuality))
            return;

        args.Handled = true;
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.ShovelTime, new WGOpenBurrowDoAfterEvent(), ent, ent, args.Used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                MultiplyDelay = false,
            }))
            return;

        _body.Tell(args.User, Loc.GetString("wg-chitinid-burrow-shovel"));
        foreach (var inside in ent.Comp.Inside.ContainedEntities)
        {
            if (HasComp<WGInBurrowComponent>(inside))
                _popup.PopupEntity(Loc.GetString("wg-chitinid-burrow-shovel-inside"), inside, inside, PopupType.MediumCaution);
        }
    }

    private void OnShovelled(Entity<WGBurrowComponent> ent, ref WGOpenBurrowDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        FallIn(ent);
    }

    /// <summary>A blow from outside. Those inside can't knock their way out ahead of the climb.</summary>
    private void OnBlow(Entity<WGBurrowComponent> ent, ref DamageChangedEvent args)
    {
        if (args.Origin is { } origin && IsWithin(origin, ent))
            return;

        if (args.DamageDelta is { } delta && DamageSpecifier.GetPositive(delta).GetTotal() >= ent.Comp.HardBlow)
            FallIn(ent);
    }

    /// <summary>A few feet of loose earth stop no blast.</summary>
    private void OnExplode(Entity<WGBurrowComponent> ent, ref BeforeExplodeEvent args)
    {
        args.Contents.AddRange(ent.Comp.Inside.ContainedEntities);
    }

    /// <summary>The ground went out from under it.</summary>
    private void OnLoosened(Entity<WGBurrowComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && !args.Detaching && !args.Reanchoring && !TerminatingOrDeleted(ent))
            FallIn(ent);
    }

    /// <summary>However it is deleted, nobody goes with it, unless their whole world does.</summary>
    private void OnTerminating(Entity<WGBurrowComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TerminatingOrDeleted(Transform(ent).MapUid))
            Release(ent);
    }

    private void OnExamined(Entity<WGBurrowComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString(IsOccupied(ent.Comp) ? "wg-chitinid-burrow-examine-occupied" : "wg-chitinid-burrow-examine-empty"));
    }

    /// <summary>A hull that comes down on a burrow presses it in. Those inside get out from under it, and never up into it.</summary>
    private void OnHullLanded(ref ShuttleFlattenEvent args)
    {
        var pressed = new List<Entity<WGBurrowComponent>>();
        var burrows = EntityQueryEnumerator<WGBurrowComponent, TransformComponent>();
        while (burrows.MoveNext(out var uid, out var burrow, out var xform))
        {
            if (xform.MapUid == args.MapUid && IsUnder(args.AABBs, _transform.GetWorldPosition(xform)))
                pressed.Add((uid, burrow));
        }

        foreach (var burrow in pressed)
        {
            FallIn(burrow, args.AABBs);
        }
    }

    /// <summary>Ends a burrow and lets everyone out. <paramref name="hulls"/> are areas a landing hull covers.</summary>
    private void FallIn(Entity<WGBurrowComponent> ent, List<Box2>? hulls = null)
    {
        if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        var spot = Transform(ent).Coordinates;
        Release(ent, hulls);
        _audio.PlayPvs(CaveIn, spot);
        _popup.PopupCoordinates(Loc.GetString("wg-chitinid-burrow-falls-in"), spot);
        QueueDel(ent);
    }

    private void Release(Entity<WGBurrowComponent> ent, List<Box2>? hulls = null)
    {
        if (ent.Comp.Inside.ContainedEntities.Count > 0)
            _containers.EmptyContainer(ent.Comp.Inside, true, WayOut(ent, hulls));
    }

    /// <summary>
    /// Where someone who climbs out stands: on the burrow's own tile, whatever loose thing lies there. If a hull or something
    /// built has come to cover that, it is the first open ground reached from it, tile by tile, without going through anything
    /// built. The way may lead under a hull and never ends there.
    /// </summary>
    private EntityCoordinates WayOut(EntityUid burrow, List<Box2>? hulls = null)
    {
        var xform = Transform(burrow);
        if (xform.MapUid is not { } map || !TryComp<MapGridComponent>(map, out var ground))
            return xform.Coordinates;

        var origin = _map.TileIndicesFor(map, ground, xform.Coordinates);
        var seen = new HashSet<Vector2i> { origin };
        var next = new Queue<Vector2i>();
        next.Enqueue(origin);
        while (next.TryDequeue(out var tile))
        {
            var blocked = IsBuiltOn((map, ground), tile);
            if (!blocked)
            {
                var spot = _map.GridTileToLocal(map, ground, tile);
                var world = _transform.ToMapCoordinates(spot).Position;
                if ((hulls == null || !IsUnder(hulls, world)) && (!_map.TryFindGridAt(map, world, out var over, out _) || over == map))
                    return spot;
            }
            else if (tile != origin)
            {
                continue;
            }

            foreach (var step in Steps)
            {
                var neighbour = tile + step;
                if (Math.Abs(neighbour.X - origin.X) <= Reach && Math.Abs(neighbour.Y - origin.Y) <= Reach
                    && _map.TryGetTileRef(map, ground, neighbour, out var tileRef) && !tileRef.Tile.IsEmpty && seen.Add(neighbour))
                    next.Enqueue(neighbour);
            }
        }

        return xform.Coordinates;
    }

    /// <summary>Whether something anchored on a ground tile would stop a body.</summary>
    private bool IsBuiltOn(Entity<MapGridComponent> ground, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(ground.Owner, ground.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide && body.Hard
                && (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return true;
        }

        return false;
    }
    private static bool IsUnder(List<Box2> hulls, System.Numerics.Vector2 spot)
    {
        foreach (var hull in hulls)
        {
            if (hull.Contains(spot))
                return true;
        }

        return false;
    }
}
