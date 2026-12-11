using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared.Destructible;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>Grows wild hives by age, keeps their brood and pays out their spoils.</summary>
public sealed partial class WGWildHiveSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWildHiveComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGWildHiveComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<WGWildHiveComponent, WGContractHuntWorthEvent>(OnHuntWorth);
    }

    private void OnMapInit(Entity<WGWildHiveComponent> ent, ref MapInitEvent args)
    {
        var now = _timing.CurTime;
        ent.Comp.NextLevel = now + ent.Comp.LevelTime;
        ent.Comp.NextBrood = now + ent.Comp.BroodInterval;
        // A new hive starts with its whole brood inside.
        while (ent.Comp.Stored.Count < Capacity(ent.Comp) && PickBrood(ent.Comp) is { } brood)
        {
            ent.Comp.Stored.Add(brood);
        }
    }

    private void OnDestruction(Entity<WGWildHiveComponent> ent, ref DestructionEventArgs args)
    {
        var coords = Transform(ent).Coordinates;
        var level = ent.Comp.Level;
        SpawnSpoils(ent.Comp.Jelly, 2 + level, coords);
        SpawnSpoils(ent.Comp.Chitin, 1 + level, coords);

        if (ent.Comp.Marker is { } marker && !TerminatingOrDeleted(marker))
            QueueDel(marker);
    }

    private void OnHuntWorth(Entity<WGWildHiveComponent> ent, ref WGContractHuntWorthEvent args)
    {
        args.Worth += ent.Comp.LevelWorth * ent.Comp.Level;
    }

    /// <summary>Ages a hive to a level at once, for admins and tests; its growth is laid out the next time someone is near.</summary>
    public void SetLevel(Entity<WGWildHiveComponent> ent, int level)
    {
        ent.Comp.Level = Math.Clamp(level, 1, ent.Comp.MaxLevel);
        ent.Comp.NextLevel = _timing.CurTime + ent.Comp.LevelTime;
    }

    /// <summary>Grows a hive and lets its brood out as a player standing by would, for admins and tests.</summary>
    public void Wake(Entity<WGWildHiveComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        ent.Comp.LastWatched = _timing.CurTime;
        Grow(ent, (gridUid, grid), xform);
        Release(ent, (gridUid, grid), xform);
    }

    /// <summary>Takes a hive's brood back inside as if nobody had been near for a while, for admins and tests.</summary>
    public void Sleep(Entity<WGWildHiveComponent> ent)
    {
        Withdraw(ent.Comp);
    }

    /// <summary>How many xenos a hive keeps at its level.</summary>
    public static int Capacity(WGWildHiveComponent hive) => hive.BroodBase + hive.Level;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextTick)
            return;

        _nextTick = now + Tick;
        var query = EntityQueryEnumerator<WGWildHiveComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var hive, out var xform))
        {
            if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            if (now >= hive.NextLevel && hive.Level < hive.MaxLevel)
            {
                hive.Level++;
                hive.NextLevel = now + hive.LevelTime;
            }

            UpdateBrood((uid, hive), now);

            var watched = PlayerNear(xform, hive.WakeRange);
            if (watched)
            {
                hive.LastWatched = now;
                Grow((uid, hive), (gridUid, grid), xform);
                Release((uid, hive), (gridUid, grid), xform);
            }
            else if (now - hive.LastWatched >= hive.SleepAfter)
                Withdraw(hive);
        }
    }

    /// <summary>Forgets brood that died and raises one more when it is short and its time has come.</summary>
    private void UpdateBrood(Entity<WGWildHiveComponent> ent, TimeSpan now)
    {
        var hive = ent.Comp;
        hive.Residents.RemoveAll(r => TerminatingOrDeleted(r) || _mobState.IsDead(r));
        if (hive.Residents.Count + hive.Stored.Count >= Capacity(hive))
        {
            // The clock starts when one is lost, not when the hive last raised one.
            hive.NextBrood = now + hive.BroodInterval;
            return;
        }

        if (now < hive.NextBrood || PickBrood(hive) is not { } brood)
            return;

        hive.Stored.Add(brood);
        hive.NextBrood = now + hive.BroodInterval;
    }

    private EntProtoId? PickBrood(WGWildHiveComponent hive)
    {
        var options = hive.Brood.Where(b => b.MinLevel <= hive.Level && b.Weight > 0f).ToList();
        if (options.Count == 0)
            return null;

        var roll = _random.NextFloat() * options.Sum(b => b.Weight);
        foreach (var option in options)
        {
            roll -= option.Weight;
            if (roll <= 0f)
                return option.Entity;
        }

        return options[^1].Entity;
    }

    /// <summary>Lays out the eggs, resin and pylon of every level not laid out yet.</summary>
    private void Grow(Entity<WGWildHiveComponent> ent, Entity<MapGridComponent> grid, TransformComponent xform)
    {
        var hive = ent.Comp;
        var centre = _map.TileIndicesFor(grid, grid.Comp, xform.Coordinates);
        while (hive.Grown < hive.Level)
        {
            hive.Grown++;
            for (var i = 0; i < hive.EggsPerLevel; i++)
            {
                SpawnNear(hive.Egg, grid, centre, 1, 3);
            }

            for (var i = 0; i < hive.WallsPerLevel && hive.Walls.Count > 0; i++)
            {
                SpawnNear(_random.Pick(hive.Walls), grid, centre, 4, 6);
            }

            if (hive.Grown == hive.PylonLevel)
                hive.PylonPending = true;
        }

        // Lost eggs and walls are only looks, but the pylon heals the brood, so a blocked one waits for room.
        if (hive.PylonPending && hive.Pylon is { } pylon && SpawnNear(pylon, grid, centre, 3, 5) != null)
            hive.PylonPending = false;
    }

    /// <summary>Sends out the brood kept inside.</summary>
    private void Release(Entity<WGWildHiveComponent> ent, Entity<MapGridComponent> grid, TransformComponent xform)
    {
        var hive = ent.Comp;
        if (hive.Stored.Count == 0)
            return;

        var centre = _map.TileIndicesFor(grid, grid.Comp, xform.Coordinates);
        for (var i = hive.Stored.Count - 1; i >= 0; i--)
        {
            if (SpawnNear(hive.Stored[i], grid, centre, 1, 3, anchored: false) is not { } xeno)
                continue;

            hive.Residents.Add(xeno);
            hive.Stored.RemoveAt(i);
        }
    }

    /// <summary>Takes the living brood back inside once nobody is near, so nothing walks unloaded rock.</summary>
    private void Withdraw(WGWildHiveComponent hive)
    {
        for (var i = hive.Residents.Count - 1; i >= 0; i--)
        {
            var xeno = hive.Residents[i];
            // One a player has taken over stays out, and stays in the brood for bounties until it dies.
            if (TryComp<MindContainerComponent>(xeno, out var mind) && mind.HasMind)
                continue;

            if (MetaData(xeno).EntityPrototype is { } proto)
                hive.Stored.Add(proto.ID);

            hive.Residents.RemoveAt(i);
            QueueDel(xeno);
        }
    }

    /// <summary>Spawns something on a free floor tile between two distances of a tile, or nothing if none is found.</summary>
    private EntityUid? SpawnNear(EntProtoId proto, Entity<MapGridComponent> grid, Vector2i centre, int min, int max, bool anchored = true)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var offset = new Vector2i(_random.Next(-max, max + 1), _random.Next(-max, max + 1));
            var distance = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
            if (distance < min || distance > max)
                continue;

            var tile = centre + offset;
            if (!FreeTile(grid, tile, anchored))
                continue;

            return Spawn(proto, _map.GridTileToLocal(grid, grid.Comp, tile));
        }

        return null;
    }

    /// <summary>Loaded floor with nothing standing on it but weeds; mobs only need it unblocked.</summary>
    private bool FreeTile(Entity<MapGridComponent> grid, Vector2i tile, bool anchored)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || _turf.IsSpace(tileRef)
            || _turf.IsTileBlocked(grid, tile, CollisionGroup.Impassable, grid.Comp))
            return false;

        if (!anchored)
            return true;

        var standing = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp, tile);
        while (standing.MoveNext(out var other))
        {
            if (other is { } uid && !HasComp<XenoWeedsComponent>(uid))
                return false;
        }

        return true;
    }

    private void SpawnSpoils(EntProtoId proto, int count, EntityCoordinates coords)
    {
        for (var i = 0; i < count; i++)
        {
            Spawn(proto, coords.Offset(_random.NextVector2(0.4f)));
        }
    }

    /// <summary>Whether a player's living character stands within range on the same map.</summary>
    private bool PlayerNear(TransformComponent xform, float range)
    {
        var at = _transform.GetMapCoordinates(xform);
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } body || HasComp<GhostComponent>(body) || _mobState.IsDead(body))
                continue;

            var bodyAt = _transform.GetMapCoordinates(body);
            if (bodyAt.MapId == at.MapId && (bodyAt.Position - at.Position).LengthSquared() <= range * range)
                return true;
        }

        return false;
    }
}
