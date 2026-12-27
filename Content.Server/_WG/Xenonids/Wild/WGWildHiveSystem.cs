using System.Linq;
using Content.Server._WG.Caverns;
using Content.Server._WG.Contracts;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Shared._WG.RMCCore.Sprite;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Markers;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Content.Server.Ghost.Roles.Events;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared._WG.Xenonids.Wild;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared.Destructible;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Roles.Components;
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

/// <summary>Grows wild hives by age, keeps their brood, offers it to ghosts and pays out their spoils.</summary>
public sealed partial class WGWildHiveSystem : EntitySystem
{
    [Dependency] private GhostRoleSystem _ghostRole = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGCavernStairsSystem _stairs = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedRMCSpriteSystem _sprite = default!;
    [Dependency] private SharedXenoHiveSystem _hives = default!;

    private bool _starterReserveGranted;
    private static readonly TimeSpan EarlyInterval = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _starterReserveGranted = false);
        SubscribeLocalEvent<WGWildHiveComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
        SubscribeLocalEvent<WGWildHiveComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGWildHiveComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGWildHiveComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<WGWildHiveComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGXenoWildComponent, GhostRoleSpawnerUsedEvent>(OnTaken);
        SubscribeLocalEvent<NewXenoEvolvedEvent>(OnEvolved);
        SubscribeLocalEvent<XenoDevolvedEvent>(OnDevolved);
        SubscribeLocalEvent<WGWildHiveComponent, WGContractHuntWorthEvent>(OnHuntWorth);
    }

    /// <summary>All natural hives share one deadline, including cores placed after round start.</summary>
    public TimeSpan Remaining
    {
        get
        {
            var elapsed = _ticker.RunLevel == GameRunLevel.PreRoundLobby ? TimeSpan.Zero : _ticker.RoundDuration();
            return TimeSpan.FromSeconds(_config.GetCVar(WGXenoCVars.HiveMaturationSeconds)) - elapsed;
        }
    }

    /// <summary>Aerumna's cavern carries the wild hive range. Its surface links to the same map.</summary>
    public bool IsMaturingOnAerumna(EntityUid uid)
    {
        if (Remaining <= TimeSpan.Zero || Transform(uid).MapUid is not { } map)
            return false;

        return HasComp<WGWildHiveRangeComponent>(map) ||
               TryComp<WGCavernGroundComponent>(map, out var ground) && HasComp<WGWildHiveRangeComponent>(ground.Cavern);
    }

    private void OnBeforeDamage(Entity<WGWildHiveComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (IsMaturingOnAerumna(ent))
            args.Cancelled = true;
    }

    private void OnExamined(Entity<WGWildHiveComponent> ent, ref ExaminedEvent args)
    {
        if (IsMaturingOnAerumna(ent))
            args.PushMarkup(Loc.GetString("wg-wild-hive-hardened", ("seconds", (int) Math.Ceiling(Remaining.TotalSeconds))));
    }

    /// <summary>Only the first played Queen on Aerumna gets a top-up, even if the hive is rebuilt.</summary>
    private void CheckStarterReserve()
    {
        if (_starterReserveGranted || Remaining <= TimeSpan.Zero ||
            _hives.GetHiveByName(SharedXenoHiveSystem.DefaultHiveName) is not { } hive ||
            hive.Comp.CurrentQueen is not { } queen || !HasComp<ActorComponent>(queen) ||
            _mobState.IsDead(queen) || !IsMaturingOnAerumna(queen))
            return;

        _starterReserveGranted = true;
        if (hive.Comp.BurrowedLarva < 2)
            _hives.ChangeBurrowedLarva(hive, 2 - hive.Comp.BurrowedLarva);
    }

    /// <summary>Change schedules once at the boundary, leaving no accelerated replacement pending.</summary>
    private void UpdateMaturation(Entity<WGWildHiveComponent> ent, TimeSpan now)
    {
        var maturing = IsMaturingOnAerumna(ent);
        if (maturing == ent.Comp.Maturing)
            return;

        ent.Comp.Maturing = maturing;
        ent.Comp.Replacing = false;
        ent.Comp.NextBrood = now + (maturing ? EarlyInterval : ent.Comp.BroodInterval);
        if (maturing)
            RemComp<DeletedByWeedKillerComponent>(ent);
        else
            EnsureComp<DeletedByWeedKillerComponent>(ent);
        _sprite.SetColor(ent.Owner, maturing ? Color.FromHex("#D800FF") : Color.White);
    }

    private void OnMapInit(Entity<WGWildHiveComponent> ent, ref MapInitEvent args)
    {
        var now = _timing.CurTime;
        ent.Comp.NextLevel = now + ent.Comp.LevelTime;
        ent.Comp.NextBrood = now + ent.Comp.BroodInterval;
        UpdateMaturation(ent, now);
        // A new hive starts with its whole brood inside.
        while (ent.Comp.Stored.Count < Capacity(ent.Comp) && PickBrood(ent.Comp) is { } brood)
        {
            ent.Comp.Stored.Add(brood);
        }

        SyncRole(ent);
    }

    private void OnDestruction(Entity<WGWildHiveComponent> ent, ref DestructionEventArgs args)
    {
        var coords = Transform(ent).Coordinates;
        var level = ent.Comp.Level;
        SpawnSpoils(ent.Comp.Jelly, 2 + level, coords);
        SpawnSpoils(ent.Comp.Chitin, 1 + level, coords);
        if (level >= 3)
            SpawnSpoils("WGXenoPlasmaSample", level - 2, coords);

        Unmark(ent.Comp);
    }

    /// <summary>A core deleted any other way takes its marks with it too.</summary>
    private void OnShutdown(Entity<WGWildHiveComponent> ent, ref ComponentShutdown args)
    {
        Unmark(ent.Comp);
    }

    private void Unmark(WGWildHiveComponent hive)
    {
        if (hive.Marker is { } marker && !TerminatingOrDeleted(marker))
            QueueDel(marker);
        if (hive.Signal is { } signal && !TerminatingOrDeleted(signal))
            QueueDel(signal);

        hive.Marker = null;
        hive.Signal = null;
    }

    /// <summary>A ghost took a xeno from the brood: it comes out of the core and stays out, as one a player took does.</summary>
    private void OnTaken(Entity<WGXenoWildComponent> xeno, ref GhostRoleSpawnerUsedEvent args)
    {
        if (!TryComp<WGWildHiveComponent>(args.Spawner, out var hive))
            return;

        if (MetaData(xeno).EntityPrototype is { } proto)
            hive.Stored.Remove(proto.ID);
        hive.Residents.Add(xeno);

        var coreXform = Transform(args.Spawner);
        if (coreXform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var centre = _map.TileIndicesFor(gridUid, grid, coreXform.Coordinates);
            if (FreeTileNear((gridUid, grid), centre, 1, 3, anchored: false) is { } tile)
                _transform.SetCoordinates(xeno, _map.GridTileToLocal(gridUid, grid, tile));
        }

        // The spawner takes the next one from the brood, even before the counts are set again.
        if (TryComp<GhostRoleMobSpawnerComponent>(args.Spawner, out var spawner) && hive.Stored.Count > 0)
            spawner.Prototype = hive.Stored[^1];
    }

    private void OnEvolved(ref NewXenoEvolvedEvent ev) => ReplaceResident(ev.OldXeno.Owner, ev.NewXeno);

    private void OnDevolved(ref XenoDevolvedEvent ev) => ReplaceResident(ev.OldXeno, ev.NewXeno);

    /// <summary>A caste change keeps the same brood slot until the new body dies.</summary>
    private void ReplaceResident(EntityUid previous, EntityUid current)
    {
        var hives = AllEntityQuery<WGWildHiveComponent>();
        while (hives.MoveNext(out _, out var hive))
        {
            var index = hive.Residents.IndexOf(previous);
            if (index < 0)
                continue;

            hive.Residents[index] = current;
            return;
        }
    }

    /// <summary>Offers ghosts one slot for each xeno kept inside, each the next to come out.</summary>
    private void SyncRole(Entity<WGWildHiveComponent> ent)
    {
        if (!TryComp<GhostRoleMobSpawnerComponent>(ent, out var spawner))
            return;

        if (ent.Comp.Stored.Count > 0)
            spawner.Prototype = ent.Comp.Stored[^1];
        _ghostRole.SetCurrent((ent, spawner), 0);
        _ghostRole.SetAvailable((ent, spawner), ent.Comp.Stored.Count);
    }

    private void OnHuntWorth(Entity<WGWildHiveComponent> ent, ref WGContractHuntWorthEvent args)
    {
        if (!IsMaturingOnAerumna(ent))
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
        SyncRole(ent);
    }

    /// <summary>Takes a hive's brood back inside as if nobody had been near for a while, for admins and tests.</summary>
    public void Sleep(Entity<WGWildHiveComponent> ent)
    {
        Withdraw(ent.Comp);
        SyncRole(ent);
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
        CheckStarterReserve();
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

            UpdateMaturation((uid, hive), now);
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

            SyncRole((uid, hive));
        }
    }

    /// <summary>Forgets brood that died and raises one more when it is short and its time has come.</summary>
    private void UpdateBrood(Entity<WGWildHiveComponent> ent, TimeSpan now)
    {
        var hive = ent.Comp;
        var lost = hive.Residents.RemoveAll(r => TerminatingOrDeleted(r) || _mobState.IsDead(r));
        var interval = hive.Maturing ? EarlyInterval : hive.BroodInterval;
        var full = hive.Residents.Count + hive.Stored.Count >= Capacity(hive);
        if (full || lost > 0 && (!hive.Maturing || !hive.Replacing))
        {
            hive.Replacing = !full;
            hive.NextBrood = now + interval;
            return;
        }

        if (now < hive.NextBrood || PickBrood(hive) is not { } brood)
            return;

        hive.Stored.Add(brood);
        hive.NextBrood = now + interval;
        hive.Replacing = hive.Residents.Count + hive.Stored.Count < Capacity(hive);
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
            // Only untouched wild guards can go back into storage.
            if (!HasComp<WGXenoWildComponent>(xeno) ||
                TryComp<MindContainerComponent>(xeno, out var mind) && mind.HasMind)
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
        return FreeTileNear(grid, centre, min, max, anchored) is { } tile
            ? SpawnAttachedTo(proto, _map.GridTileToLocal(grid, grid.Comp, tile))
            : null;
    }

    /// <summary>A random free floor tile between two distances of a tile, or null if a few tries find none.</summary>
    private Vector2i? FreeTileNear(Entity<MapGridComponent> grid, Vector2i centre, int min, int max, bool anchored)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var offset = new Vector2i(_random.Next(-max, max + 1), _random.Next(-max, max + 1));
            var distance = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
            if (distance < min || distance > max)
                continue;

            var tile = centre + offset;
            if (FreeTile(grid, tile, anchored))
                return tile;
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

        if (_stairs.IsNearOpening(grid.Owner, tile))
            return false;

        var standing = _map.GetAnchoredEntities(grid, grid.Comp, tile);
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
            SpawnAttachedTo(proto, coords.Offset(_random.NextVector2(0.4f)));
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
