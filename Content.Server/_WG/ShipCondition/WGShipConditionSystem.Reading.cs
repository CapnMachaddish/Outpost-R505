using Content.Server._Mono.FireControl;
using Content.Server._WG.Drydock;
using Content.Server._WG.StructureIntegrity;
using Content.Server.Atmos.Components;
using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._Mono.Ships;
using Content.Shared._WG.ShipCondition;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipCondition;

public sealed partial class WGShipConditionSystem
{
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private StructureIntegritySystem _integrity = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGDrydockSystem _drydock = default!;
    [Dependency] private WGHullSectionSystem _sections = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<TagPrototype> DiagonalTag = "Diagonal";

    /// <summary>One in this many recorded parts of a group, and at least one, may be taken out by hand without counting.</summary>
    private const int TakenOutShare = 4;

    /// <summary>The kinds of thing a condition is made of, in the order of <see cref="Weights"/>.</summary>
    private enum Group : byte
    {
        Hull,
        Walls,
        Engines,
        Power,
        Weapons,
        Shields,
    }

    /// <summary>How much each group counts towards the overall condition.</summary>
    private static readonly float[] Weights = { 0.35f, 0.25f, 0.15f, 0.1f, 0.1f, 0.05f };

    /// <summary>The group of each entity prototype met so far; null for parts that don't count.</summary>
    private readonly Dictionary<string, Group?> _groups = new();

    /// <summary>The ship being read, or null between readings.</summary>
    private EntityUid? _reading;
    private readonly List<Vector2i> _chunks = new();
    private int _nextChunk;
    private readonly GroupCount[] _counts = new GroupCount[Weights.Length];

    /// <summary>
    /// Whether the reading is still gathering the ship's recorded parts, chunk by chunk. No part of the record may stand in
    /// for another, wherever aboard it was moved, so they are all known before the first is looked for.
    /// </summary>
    private bool _reserving;

    /// <summary>All recorded parts of the ship being read, and the replacements already counted.</summary>
    private readonly HashSet<NetEntity> _claimed = new();

    /// <summary>What one group adds up to over a reading.</summary>
    private struct GroupCount
    {
        public int Recorded;
        public int TakenOut;

        /// <summary>The health shares of the parts still there.</summary>
        public float Remaining;
    }

    /// <summary>Starts on the next queued ship that can be read. False once none is left.</summary>
    private bool BeginNext()
    {
        while (_queue.TryDequeue(out var ship))
        {
            if (!_ships.TryGetValue(ship, out var known))
                continue;

            // A record modified this very tick could change again unseen, so that ship waits for the next ask.
            if (!TryComp<ShipRepairDataComponent>(ship, out var data) || data.LastModifiedTick >= _timing.CurTick)
            {
                known.Queued = false;
                continue;
            }

            known.Changed = false;
            known.Record = data.LastModifiedTick;
            _chunks.Clear();
            _chunks.AddRange(data.Chunks.Keys);
            _nextChunk = 0;
            _reserving = true;
            _claimed.Clear();
            Array.Clear(_counts);
            _reading = ship;
            return true;
        }

        return false;
    }

    /// <summary>Reads one chunk of the current ship's record, and ends the reading after the last. Returns what it cost.</summary>
    private int ReadChunk()
    {
        if (_reading is not { } ship)
            return 0;

        if (!_ships.TryGetValue(ship, out var known)
            || !TryComp<ShipRepairDataComponent>(ship, out var data)
            || !TryComp<MapGridComponent>(ship, out var grid))
        {
            if (known != null)
                known.Queued = false;
            _reading = null;
            return 0;
        }

        if (_reserving && _nextChunk >= _chunks.Count)
        {
            _reserving = false;
            _nextChunk = 0;
        }

        if (_nextChunk >= _chunks.Count)
        {
            known.Value = Sum();
            known.Queued = false;
            known.NextRead = _timing.CurTime + ReadInterval;
            _reading = null;
            return 0;
        }

        var index = _chunks[_nextChunk++];
        if (!data.Chunks.TryGetValue(index, out var chunk))
            return 1;

        if (_reserving)
            return Reserve(chunk);

        return ReadTiles((ship, grid), known, index, chunk, data.ChunkSize) + ReadParts((ship, grid), data, chunk);
    }

    /// <summary>Notes the parts a chunk has on record.</summary>
    private int Reserve(ShipRepairChunk chunk)
    {
        foreach (var spec in chunk.Entities.Values)
        {
            if (spec.OriginalEntity is { } original)
                _claimed.Add(original);
        }

        return Math.Max(1, chunk.Entities.Count);
    }

    private int ReadTiles(Entity<MapGridComponent> ship, KnownShip known, Vector2i chunkIndex, ShipRepairChunk chunk, int size)
    {
        ref var hull = ref _counts[(int) Group.Hull];
        var cost = 0;
        for (var i = 0; i < chunk.Tiles.Length; i++)
        {
            var stored = chunk.Tiles[i];
            if (stored == Tile.Empty.TypeId)
                continue;

            cost++;
            hull.Recorded++;
            var index = new Vector2i(chunkIndex.X * size + i % size, chunkIndex.Y * size + i / size);
            if (IsDeck(_map.GetTileRef(ship, index).Tile.TypeId, stored))
            {
                hull.Remaining += 1f;
                known.OpenedTiles?.Remove(index);
            }
            else if (known.OpenedTiles?.Contains(index) == true)
            {
                hull.TakenOut++;
            }
        }

        return cost;
    }

    /// <summary>The recorded tile at a place on a grid, or null if there is none.</summary>
    private static int? StoredTile(ShipRepairDataComponent data, Vector2i index)
    {
        var size = data.ChunkSize;
        var chunkIndex = new Vector2i((int) MathF.Floor(index.X / (float) size), (int) MathF.Floor(index.Y / (float) size));
        if (!data.Chunks.TryGetValue(chunkIndex, out var chunk))
            return null;

        var at = index.X - chunkIndex.X * size + (index.Y - chunkIndex.Y * size) * size;
        return at < chunk.Tiles.Length && chunk.Tiles[at] != Tile.Empty.TypeId ? chunk.Tiles[at] : null;
    }

    /// <summary>
    /// Whether the tile still does what the recorded one did. Any closed floor does, whether a player laid another or a
    /// blast stripped it to its plating; bare lattice doesn't, unless the record has lattice there.
    /// </summary>
    private bool IsDeck(int current, int stored)
    {
        if (current == stored)
            return true;

        return current != Tile.Empty.TypeId && (!IsOpen(current) || IsOpen(stored));
    }

    private bool IsOpen(int tile)
    {
        return _tileDefs[tile] is ContentTileDefinition { MapAtmosphere: true };
    }

    private int ReadParts(Entity<MapGridComponent> ship, ShipRepairDataComponent data, ShipRepairChunk chunk)
    {
        var cost = 0;
        foreach (var spec in chunk.Entities.Values)
        {
            cost++;
            if (GroupOf(data.EntityPalette[spec.ProtoIndex].Id) is not { } group)
                continue;

            ref var count = ref _counts[(int) group];
            count.Recorded++;
            var known = spec.OriginalEntity is { } net && TryGetEntity(net, out var found) && !TerminatingOrDeleted(found.Value) ? found : null;
            if (known is { } original
                && TryComp(original, out TransformComponent? xform)
                && xform.GridUid == ship.Owner
                && xform.Anchored)
            {
                count.Remaining += HealthShare(original);
                // A removal that was called off, or a part an admin put back.
                if (_takenOut.Count > 0 && spec.OriginalEntity is { } back)
                    _takenOut.Remove(back);
                continue;
            }

            cost += MissingCost;
            if (FindReplacement(ship, spec, group) is { } replacement)
            {
                count.Remaining += HealthShare(replacement);
                continue;
            }

            // Whether it counts as lost rests on where it is, which no event on this ship tells of.
            if (known is { } away)
                EnsureComp<WGShipPartAwayComponent>(away).Ships.Add(ship);

            // What the drydock wouldn't call missing was unbolted or carried off, which only a person does.
            if (spec.OriginalEntity is { } gone && _takenOut.Contains(gone) || !_drydock.IsMissing(ship, spec))
                count.TakenOut++;
        }

        return cost;
    }

    /// <summary>
    /// A part of the same group on a missing part's tile that isn't on record itself, such as a wall built back by hand
    /// or a better engine. Each stands in for one part.
    /// </summary>
    private EntityUid? FindReplacement(Entity<MapGridComponent> ship, ShipRepairEntitySpecifier spec, Group group)
    {
        var anchored = _map.GetAnchoredEntities(ship, _sections.TileOf(ship, spec.LocalPosition));
        while (anchored.MoveNext(out var uid))
        {
            if (TerminatingOrDeleted(uid.Value)
                || MetaData(uid.Value).EntityPrototype?.ID is not { } proto
                || GroupOf(proto) != group)
                continue;

            if (_claimed.Add(GetNetEntity(uid.Value)))
                return uid.Value;
        }

        return null;
    }

    /// <summary>The share of its health a standing part has left, as examining it shows; 1 if it can't be destroyed.</summary>
    private float HealthShare(EntityUid part)
    {
        // Nearly every part is undamaged, so its destruction threshold is only looked up when it isn't.
        if (!TryComp<DamageableComponent>(part, out var damage)
            || damage.TotalDamage <= FixedPoint2.Zero
            || !TryComp<DestructibleComponent>(part, out var destructible)
            || !_integrity.TryGetIntegrity((part, destructible), out var current, out var max))
            return 1f;

        return current / (float) max;
    }

    /// <summary>The group an entity prototype counts in, or null. Walls follow the cockpit's rule for hull structures.</summary>
    private Group? GroupOf(string id)
    {
        if (_groups.TryGetValue(id, out var known))
            return known;

        Group? group = null;
        if (_prototype.TryIndex<EntityPrototype>(id, out var proto))
        {
            if (proto.HasComp<ThrusterComponent>(Factory) || proto.HasComp<FTLDriveComponent>(Factory))
                group = Group.Engines;
            else if (proto.HasComp<HardpointAnchorableOnlyComponent>(Factory) || proto.HasComp<FireControllableComponent>(Factory))
                group = Group.Weapons;
            else if (proto.HasComp<ShipShieldEmitterComponent>(Factory))
                group = Group.Shields;
            else if (proto.HasComp<PowerSupplierComponent>(Factory) || proto.HasComp<PowerNetworkBatteryComponent>(Factory))
                group = Group.Power;
            else if (IsWall(proto))
                group = Group.Walls;
        }

        _groups[id] = group;
        return group;
    }

    private bool IsWall(EntityPrototype proto)
    {
        var tagged = proto.TryComp<TagComponent>(out var tags, Factory);
        if (tagged && (_tags.HasTag(tags!, WallTag) || _tags.HasTag(tags!, WindowTag)))
            return true;

        return proto.HasComp<AirtightComponent>(Factory)
               && (proto.HasComp<DoorComponent>(Factory) || tagged && _tags.HasTag(tags!, DiagonalTag));
    }

    /// <summary>Turns the finished reading into a condition, or null if the record holds no hull.</summary>
    private WGShipCondition? Sum()
    {
        if (_counts[(int) Group.Hull].Recorded == 0)
            return null;

        var shares = new float[_counts.Length];
        var total = 0f;
        var weight = 0f;
        for (var i = 0; i < _counts.Length; i++)
        {
            shares[i] = Share(_counts[i]);
            if (!WGShipCondition.IsFitted(shares[i]))
                continue;

            total += shares[i] * Weights[i];
            weight += Weights[i];
        }

        return new WGShipCondition(
            weight > 0f ? Math.Clamp(total / weight, 0f, 1f) : 0f,
            shares[(int) Group.Hull],
            shares[(int) Group.Walls],
            shares[(int) Group.Engines],
            shares[(int) Group.Power],
            shares[(int) Group.Weapons],
            shares[(int) Group.Shields]);
    }

    /// <summary>A group's share. Parts taken out by hand leave the count, up to one in <see cref="TakenOutShare"/>.</summary>
    private static float Share(GroupCount count)
    {
        var excused = Math.Min(count.TakenOut, Math.Max(1, count.Recorded / TakenOutShare));
        var expected = count.Recorded - excused;
        return expected > 0 ? Math.Clamp(count.Remaining / expected, 0f, 1f) : WGShipCondition.NotFitted;
    }
}
