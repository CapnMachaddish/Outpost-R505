using System.Linq;
using System.Numerics;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.DoAfter;
using Content.Shared.Light.Components;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.ShipRepair;

/// <summary>SRD rules for broken hulls: which grid a click works on, where the hull may be rebuilt, and reattaching sections.</summary>
public sealed partial class WGHullSectionSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedChargesSystem _charges = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How far a section may sit from its place on the hull, in tiles, and still be reattached.</summary>
    public const float ReattachRange = 32f;

    /// <summary>Seconds every reattach takes, before the tool's time multiplier.</summary>
    public const float ReattachBaseTime = 5f;

    /// <summary>Seconds each tile of the section adds.</summary>
    public const float ReattachTimePerTile = 0.1f;

    /// <summary>The longest a reattach takes, before the tool's time multiplier.</summary>
    public const float ReattachMaxTime = 30f;

    /// <summary>Half the side of the box tested for another grid on a tile; it stays inside the tile at any rotation.</summary>
    private const float OccupancyHalfExtent = 0.35f;

    /// <summary>How far a part must reach past a tile's centre to count as covering it, so fixtures that only touch don't.</summary>
    private const float FootprintMargin = 0.05f;

    /// <summary>The four tiles that share an edge with a tile; grid splitting counts only these as joined.</summary>
    private static readonly Vector2i[] EdgeNeighbours = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShipRepairToolComponent, WGHullReattachDoAfterEvent>(OnReattachDoAfter);
    }

    /// <summary>
    /// The grid an SRD click works on: a section, hull or other grid with a tile under the click, then the user's own
    /// grid unless it is planet ground or a section, then a hull beside the click, then the section the user stands on,
    /// then another grid beside the click, then planet ground.
    /// </summary>
    public Entity<MapGridComponent>? PickTarget(TransformComponent toolXform, Vector2 clickWorld)
    {
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(toolXform.MapID, Box2.CenteredAround(clickWorld, new Vector2(0.1f, 0.1f)), ref grids, true, false);

        Entity<MapGridComponent>? section = null, hull = null, other = null;
        foreach (var grid in grids)
        {
            if (IsGround(grid) || _map.GetTileRef(grid, _map.WorldToTile(grid, grid.Comp, clickWorld)).Tile.IsEmpty)
                continue;

            if (IsSection(grid))
                section ??= grid;
            else if (HasComp<ShipRepairDataComponent>(grid))
                hull ??= grid;
            else
                other ??= grid;
        }

        if ((section ?? hull ?? other) is { } hit)
            return hit;

        // Standing on the ship and clicking into a hole in it. From a section, a click beside the hull means the hull.
        Entity<MapGridComponent>? own = null;
        if (toolXform.GridUid is { } ownUid && !IsGround(ownUid) && TryComp<MapGridComponent>(ownUid, out var ownGrid))
            own = (ownUid, ownGrid);

        if (own is { } ship && !IsSection(ship))
            return ship;

        grids.Clear();
        _map.FindGridsIntersecting(toolXform.MapID, Box2.CenteredAround(clickWorld, new Vector2(1.5f, 1.5f)), ref grids, false, false);

        Entity<MapGridComponent>? near = null;
        foreach (var grid in grids)
        {
            if (IsGround(grid))
                continue;

            if (HasComp<ShipRepairDataComponent>(grid))
                return grid;

            near ??= grid;
        }

        if ((own ?? near) is { } fallback)
            return fallback;

        if (toolXform.GridUid is { } ground && TryComp<MapGridComponent>(ground, out var groundGrid))
            return (ground, groundGrid);

        return null;
    }

    /// <summary>Whether a grid is a section still linked to a hull; one given a snapshot of its own is a hull.</summary>
    public bool IsSection(EntityUid grid)
    {
        return TryComp<WGHullSectionComponent>(grid, out var section)
               && section.Hull != null
               && !HasComp<ShipRepairDataComponent>(grid);
    }

    /// <summary>The hull a section belongs to, while that hull still holds its repair snapshot.</summary>
    public bool TryGetHull(EntityUid section, out Entity<MapGridComponent> hull)
    {
        hull = default;
        if (!TryComp<WGHullSectionComponent>(section, out var link)
            || link.Hull is not { } uid
            || TerminatingOrDeleted(uid)
            || !HasComp<ShipRepairDataComponent>(uid)
            || !TryComp<MapGridComponent>(uid, out var grid))
            return false;

        hull = (uid, grid);
        return true;
    }

    /// <summary>
    /// Whether a snapshot original is debris of the hull: a gun loose aboard it, on a section broken off it, or on planet
    /// ground it was torn off onto. A repair rebuilds such a fixture and takes the original away as it does, so there is
    /// never a second one. Any other original on the hull, or on another grid, simply still exists.
    /// </summary>
    public bool IsDebrisOf(EntityUid original, EntityUid hull)
    {
        if (Transform(original).GridUid is not { } on)
            return false;

        return on == hull ? IsLooseAboard(original, hull) : IsGround(on) || TryGetHull(on, out var owner) && owner.Owner == hull;
    }

    /// <summary>
    /// Whether a snapshot original is a ship gun lying unanchored aboard its own hull, as one does once its hardpoint is
    /// shot out from under it. Only guns count: a loose machine may hold things that would be deleted with it, such as
    /// an ammo loader's rounds, a silo's stock or a patient.
    /// </summary>
    public bool IsLooseAboard(EntityUid original, EntityUid hull)
    {
        var xform = Transform(original);
        return xform.GridUid == hull && !xform.Anchored && HasComp<HardpointAnchorableOnlyComponent>(original);
    }

    /// <summary>The tile index a hull-local position falls in.</summary>
    public Vector2i TileOf(EntityUid grid, Vector2 local)
    {
        var size = CompOrNull<MapGridComponent>(grid)?.TileSize ?? 1;
        return new Vector2i((int) MathF.Floor(local.X / size), (int) MathF.Floor(local.Y / size));
    }

    /// <summary>Whether the SRD may rebuild this hull tile; tells the user why not.</summary>
    public bool CanRebuildAt(EntityUid tool, EntityUid user, EntityUid hull, Vector2i index)
    {
        if (!TryComp<MapGridComponent>(hull, out var grid))
            return false;

        if (IsOccupied((hull, grid), index, null))
            return Refuse(tool, user, "wg-ship-repair-blocked");

        if (IsReserved(hull, index))
            return Refuse(tool, user, "wg-ship-repair-reserved");

        return true;
    }

    /// <summary>Whether the SRD may rebuild a snapshot entity: <see cref="CanRebuildAt"/>, and nothing anchored in its way.</summary>
    public bool CanRebuildEntityAt(EntityUid tool, EntityUid user, EntityUid hull, ShipRepairEntitySpecifier spec, ShipRepairDataComponent data)
    {
        if (!CanRebuildAt(tool, user, hull, TileOf(hull, spec.LocalPosition)))
            return false;

        return !IsSpotTaken((hull, Comp<MapGridComponent>(hull)), spec, data) || Refuse(tool, user, "wg-ship-repair-occupied");
    }

    /// <summary>
    /// Whether something anchored since stands where a snapshot entity goes. On the entity's own tile that is whatever
    /// would stop a wrench, so only wrenchable entities are checked there. Where either one is bigger than a tile, such
    /// as a large thruster over a torn-out wall, every tile they share counts, for any entity. What the snapshot holds
    /// on a tile was built to share it, such as a window and its grille, so only something else blocks. Anything
    /// <paramref name="ignore"/> accepts never blocks.
    /// </summary>
    public bool IsSpotTaken(Entity<MapGridComponent> hull, ShipRepairEntitySpecifier spec, ShipRepairDataComponent data, Func<EntityUid, bool>? ignore = null)
    {
        var proto = data.EntityPalette[spec.ProtoIndex];
        if (!_proto.TryIndex(proto, out var entProto) || !entProto.TryComp<FixturesComponent>(out var fixtures, _factory))
            return false;

        var layer = 0;
        var mask = 0;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;
            layer |= fixture.CollisionLayer;
            mask |= fixture.CollisionMask;
        }

        if ((layer | mask) == 0)
            return false;

        var index = TileOf(hull, spec.LocalPosition);
        var wrenchable = entProto.TryComp<AnchorableComponent>(out _, _factory);
        var mounted = entProto.TryComp<HardpointAnchorableOnlyComponent>(out _, _factory);
        var tiles = Footprint(hull, fixtures, spec.LocalPosition, spec.Rotation, mounted);

        var nearby = new HashSet<EntityUid>();
        var anchored = _map.GetAnchoredEntities(hull, hull.Comp, index);
        while (anchored.MoveNext(out var uid))
        {
            nearby.Add(uid.Value);
        }

        foreach (var tile in tiles)
        {
            _lookup.GetLocalEntitiesIntersecting(hull, tile, nearby, -FootprintMargin, LookupFlags.Static, hull.Comp);
        }

        foreach (var uid in nearby)
        {
            var xform = Transform(uid);
            if (!xform.Anchored || xform.ParentUid != hull.Owner)
                continue;

            if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide || !body.Hard || !TryComp<FixturesComponent>(uid, out var otherFixtures))
                continue;

            // Living wood makes room for the wall it stood in for.
            if (HasComp<WGRootWallComponent>(uid))
                continue;

            if ((body.CollisionMask & layer) == 0 && (body.CollisionLayer & mask) == 0)
                continue;

            var at = TileOf(hull, xform.LocalPosition);
            var covered = Footprint(hull, otherFixtures, xform.LocalPosition, xform.LocalRotation, HasComp<HardpointAnchorableOnlyComponent>(uid));
            if (tiles.Count == 1 && covered.Count == 1)
            {
                if (at != index || !wrenchable)
                    continue;
            }
            else if (!tiles.Overlaps(covered) || HasComp<PoweredLightComponent>(uid))
            {
                // A light on the wall beside a big machine is no more in its way than it is in a wrench's.
                continue;
            }

            if (ignore != null && ignore(uid))
                continue;

            if (Prototype(uid)?.ID is { } other && (other != proto.Id || at != index) && InSnapshot(hull, data, uid, other, at))
                continue;

            return true;
        }

        return false;
    }

    /// <summary>
    /// The hull tiles whose centre a part's hard fixtures cover, with the tile it stands on always among them. A
    /// <paramref name="mounted"/> ship gun only takes the tile of its hardpoint: it overhangs the hull around it.
    /// </summary>
    private HashSet<Vector2i> Footprint(Entity<MapGridComponent> hull, FixturesComponent fixtures, Vector2 position, Angle rotation, bool mounted)
    {
        var tiles = new HashSet<Vector2i> { TileOf(hull, position) };
        if (mounted)
            return tiles;

        var transform = new Transform(position, rotation);
        float size = hull.Comp.TileSize;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                // A fixture thinner than twice the margin shrinks to its middle line, not past it into an inverted box.
                var bounds = fixture.Shape.ComputeAABB(transform, child);
                var shrinkX = MathF.Min(FootprintMargin, bounds.Width / 2f);
                var shrinkY = MathF.Min(FootprintMargin, bounds.Height / 2f);
                var box = new Box2(bounds.Left + shrinkX, bounds.Bottom + shrinkY, bounds.Right - shrinkX, bounds.Top - shrinkY);
                for (var x = (int) MathF.Ceiling(box.Left / size - 0.5f); x <= (int) MathF.Floor(box.Right / size - 0.5f); x++)
                {
                    for (var y = (int) MathF.Ceiling(box.Bottom / size - 0.5f); y <= (int) MathF.Floor(box.Top / size - 0.5f); y++)
                    {
                        tiles.Add(new Vector2i(x, y));
                    }
                }
            }
        }

        return tiles;
    }

    /// <summary>
    /// Whether the snapshot has this entity on the tile it stands on, or one of its prototype: a grille built by hand
    /// where the ship's own stood still belongs under its window. The palette may hold a repair prototype, so identity
    /// counts too. So does a part rebuilt there on a payment, which its one rebuild took off the snapshot.
    /// </summary>
    private bool InSnapshot(EntityUid hull, ShipRepairDataComponent data, EntityUid entity, string proto, Vector2i index)
    {
        if (TryComp<WGPaidRebuildComponent>(entity, out var paid) && paid.Ship == hull && paid.Tile == index)
            return true;

        var chunkIndex = new Vector2i((int) MathF.Floor(index.X / (float) data.ChunkSize), (int) MathF.Floor(index.Y / (float) data.ChunkSize));
        if (!data.Chunks.TryGetValue(chunkIndex, out var chunk))
            return false;

        var net = GetNetEntity(entity);
        foreach (var spec in chunk.Entities.Values)
        {
            if ((spec.OriginalEntity == net || data.EntityPalette[spec.ProtoIndex].Id == proto) && TileOf(hull, spec.LocalPosition) == index)
                return true;
        }

        return false;
    }

    /// <summary>Whether the SRD may lay this hull tile: <see cref="CanRebuildAt"/>, and joined to the hull.</summary>
    public bool CanRebuildTileAt(EntityUid tool, EntityUid user, EntityUid hull, Vector2i index)
    {
        if (!CanRebuildAt(tool, user, hull, index))
            return false;

        return !WouldSplitOff((hull, Comp<MapGridComponent>(hull)), index) || Refuse(tool, user, "wg-ship-repair-edge");
    }

    /// <summary>
    /// Whether a tile laid in an empty spot would share no edge with a hull tile, so grid splitting would break it
    /// straight off as a section of its own.
    /// </summary>
    public bool WouldSplitOff(Entity<MapGridComponent> hull, Vector2i index)
    {
        if (!hull.Comp.CanSplit || !_cfg.GetCVar(CVars.GridSplitting) || !_map.GetTileRef(hull, index).Tile.IsEmpty)
            return false;

        foreach (var offset in EdgeNeighbours)
        {
            if (!_map.GetTileRef(hull, index + offset).Tile.IsEmpty)
                return false;
        }

        return true;
    }

    /// <summary>Tells the user why the SRD won't rebuild here; always false.</summary>
    private bool Refuse(EntityUid tool, EntityUid user, string reason)
    {
        // The client may not see every nearby grid, so it only skips predicting the repair.
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString(reason), tool, user, PopupType.MediumCaution);

        return false;
    }

    /// <summary>Whether a grid other than the hull, planet ground or the ignored grid covers a hull tile in the world.</summary>
    public bool IsOccupied(Entity<MapGridComponent> hull, Vector2i index, EntityUid? ignore)
    {
        var xform = Transform(hull);
        var centre = Vector2.Transform(_map.TileCenterToVector(hull, index), _transform.GetWorldMatrix(xform));
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(xform.MapID, Box2.CenteredAround(centre, new Vector2(OccupancyHalfExtent * 2)), ref grids, false, false);

        foreach (var grid in grids)
        {
            if (grid.Owner != hull.Owner && grid.Owner != ignore && !IsGround(grid))
                return true;
        }

        return false;
    }

    /// <summary>Added to a tile index on a section, gives its index on the hull.</summary>
    public Vector2i OffsetOf(EntityUid section)
    {
        return CompOrNull<WGHullSectionComponent>(section)?.Offset ?? Vector2i.Zero;
    }

    /// <summary>Whether a hull tile is the place of a linked section on the same map and within reattach range.</summary>
    public bool IsReserved(EntityUid hull, Vector2i index)
    {
        var query = EntityQueryEnumerator<WGHullSectionComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var section, out var grid))
        {
            if (section.Hull == hull
                && !_map.GetTileRef(uid, grid, index - section.Offset).Tile.IsEmpty
                && InReattachRange(hull, (uid, grid)))
                return true;
        }

        return false;
    }

    /// <summary>Whether a section is on its hull's map and within reattach range of its place on the hull.</summary>
    public bool InReattachRange(EntityUid hull, Entity<MapGridComponent> section)
    {
        var mapId = Transform(hull).MapID;
        if (mapId == MapId.Nullspace || Transform(section).MapID != mapId)
            return false;

        return HomeOffset(hull, section) <= ReattachRange * section.Comp.TileSize;
    }

    /// <summary>How far a section's centre sits from where it belongs on the hull.</summary>
    public float HomeOffset(EntityUid hull, Entity<MapGridComponent> section)
    {
        var centre = section.Comp.LocalAABB.Center;
        var home = Vector2.Transform(centre + (Vector2) OffsetOf(section) * section.Comp.TileSize, _transform.GetWorldMatrix(hull));
        var actual = Vector2.Transform(centre, _transform.GetWorldMatrix(section));
        return Vector2.Distance(home, actual);
    }

    /// <summary>Whether a section's place on the hull is free: no hull tile at its indices and no other grid in the way.</summary>
    public bool HomeClear(Entity<MapGridComponent> hull, Entity<MapGridComponent> section)
    {
        // One broad query first; tiles are only tested one by one when another grid is near the section's place.
        var xform = Transform(hull);
        var offset = OffsetOf(section);
        var home = _transform.GetWorldMatrix(xform).TransformBox(section.Comp.LocalAABB.Translated((Vector2) offset * section.Comp.TileSize));
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(xform.MapID, home, ref grids, true, false);
        var crowded = grids.Any(grid => grid.Owner != hull.Owner && grid.Owner != section.Owner && !IsGround(grid));

        var tiles = _map.GetAllTiles(section, section.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var index = tile.Value.GridIndices + offset;
            if (!_map.GetTileRef(hull, index).Tile.IsEmpty || crowded && IsOccupied(hull, index, section))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether a section, back in its place, shares a tile edge with the hull. One that doesn't would be a separate
    /// piece of the grid, and grid splitting would break it straight off again.
    /// </summary>
    public bool TouchesHull(Entity<MapGridComponent> hull, Entity<MapGridComponent> section)
    {
        var home = OffsetOf(section);
        var tiles = _map.GetAllTiles(section, section.Comp);
        while (tiles.MoveNext(out var tile))
        {
            foreach (var offset in EdgeNeighbours)
            {
                if (!_map.GetTileRef(hull, tile.Value.GridIndices + home + offset).Tile.IsEmpty)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Seconds a reattach takes for a section of this many tiles, before the tool's time multiplier.</summary>
    public static float ReattachTime(int tiles)
    {
        return Math.Min(ReattachBaseTime + ReattachTimePerTile * tiles, ReattachMaxTime);
    }

    /// <summary>How many tiles a grid has.</summary>
    public int CountTiles(Entity<MapGridComponent> grid)
    {
        var count = 0;
        var tiles = _map.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out _))
        {
            count++;
        }

        return count;
    }

    /// <summary>Starts reattaching a section to its hull, server side; tells the user why it can't.</summary>
    public void TryStartReattach(Entity<ShipRepairToolComponent> tool, EntityUid user, Entity<MapGridComponent> section)
    {
        if (_net.IsClient || !CanReattach(tool, user, section, out _))
            return;

        var ev = new WGHullReattachDoAfterEvent { Section = GetNetEntity(section) };
        var delay = ReattachTime(CountTiles(section)) * tool.Comp.RepairTimeMultiplier;
        var args = new DoAfterArgs(EntityManager, user, delay, ev, tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            MovementThreshold = 0.5f,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        if (_doAfter.TryStartDoAfter(args))
            _audio.PlayPvs(tool.Comp.RepairSound, tool);
    }

    private void OnReattachDoAfter(Entity<ShipRepairToolComponent> ent, ref WGHullReattachDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || _net.IsClient)
            return;

        var uid = GetEntity(args.Section);
        if (TerminatingOrDeleted(uid) || !TryComp<MapGridComponent>(uid, out var grid))
            return;

        // Anything may have moved while the do-after ran.
        if (!CanReattach(ent, args.User, (uid, grid), out var hull))
            return;

        args.Handled = true;
        if (TryComp<LimitedChargesComponent>(ent, out var charges))
            _charges.UseCharges(ent, charges.Charges, charges);

        var ev = new WGHullReattachEvent(hull);
        RaiseLocalEvent(uid, ref ev);
        _popup.PopupEntity(Loc.GetString("wg-ship-repair-reattached"), ent, args.User);
    }

    /// <summary>Whether a section can go back on its hull now, joined to it; tells the user why not.</summary>
    private bool CanReattach(Entity<ShipRepairToolComponent> tool, EntityUid user, Entity<MapGridComponent> section, out Entity<MapGridComponent> hull)
    {
        string? message = null;
        if (!TryGetHull(section, out hull))
            message = Loc.GetString("wg-ship-repair-reattach-no-hull");
        else if (TryComp<ShipRepairRestrictComponent>(hull, out var restrict) && _whitelist.IsWhitelistFail(restrict.ToolWhitelist, tool))
            message = Loc.GetString("ship-repair-tool-fail-whitelist");
        else if (TryComp<LimitedChargesComponent>(tool, out var charges) && charges.Charges < charges.MaxCharges)
            message = Loc.GetString("wg-ship-repair-reattach-charge", ("charges", charges.Charges), ("max", charges.MaxCharges));
        else if (!InReattachRange(hull, section))
            message = Loc.GetString("wg-ship-repair-reattach-range");
        else if (!HomeClear(hull, section))
            message = Loc.GetString("wg-ship-repair-reattach-blocked");
        else if (!TouchesHull(hull, section))
            message = Loc.GetString("wg-ship-repair-reattach-apart");

        if (message == null)
            return true;

        _popup.PopupEntity(message, tool, user, PopupType.MediumCaution);
        return false;
    }

    private bool IsGround(EntityUid grid)
    {
        return HasComp<MapComponent>(grid);
    }
}
