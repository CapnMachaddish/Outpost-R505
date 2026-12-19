using System.Linq;
using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CodaSites;

/// <summary>
/// Fallowstone: a piece of the lost colony, whose transponder still calls home on one channel. Some pieces are drawn
/// for it; the rest are homes that stand on the sector's worlds, taken as they are and set on a slab of ground.
/// </summary>
public sealed partial class WGCodaSiteSystem
{
    private static readonly EntProtoId FallowstoneBeacon = "WGFallowstoneBeacon";
    private static readonly EntProtoId FallowstonePlans = "WGAsfBlueprintSurveyArray";
    private static readonly EntProtoId FallowstoneLamp = "WGCodaLanternPost";

    /// <summary>What a home holds: the two papers that belong in one, and one that could be anywhere in the colony.</summary>
    private static readonly EntProtoId[] FallowstoneRecords =
    {
        "WGLostWorldsScrapFallowstoneTable", "WGLostWorldsScrapFallowstoneLetter", "WGLostWorldsScrapSpawnerFallowstone",
    };

    /// <summary>How far the slab of ground reaches past a home's own tiles, in tiles.</summary>
    private const int FallowstoneGround = 5;

    private void UpdateFallowstone(TimeSpan now)
    {
        var beacons = EntityQueryEnumerator<WGFallowstoneBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out var uid, out var beacon, out var xform))
        {
            // First seen: it has been calling a long while, so the next call comes part-way through its wait.
            if (beacon.Next == TimeSpan.Zero)
            {
                beacon.Next = now + beacon.Every * _random.NextFloat(0.2f, 0.8f);
                continue;
            }

            if (now < beacon.Next)
                continue;

            beacon.Next = now + beacon.Every;
            _radio.SendRadioMessage(uid, Loc.GetString("wg-codasite-fallowstone-beacon", ("bearing", Bearing(xform))),
                beacon.Channel, uid);
        }
    }

    /// <summary>The compass bearing of a thing from the middle of the sector, in degrees.</summary>
    private int Bearing(TransformComponent xform)
    {
        var at = _transform.GetWorldPosition(xform);
        return (int) MathF.Round(MathF.Atan2(at.X, at.Y) * 180f / MathF.PI + 360f) % 360;
    }

    /// <summary>
    /// Makes a home from one of the sector's worlds into a piece of Fallowstone: nobody in it, a slab of ground round it
    /// with a dock at its edge, its own air, gravity and power, and the colony's transponder, papers and plans set down.
    /// A piece drawn for Fallowstone already has all of that and is left as it is.
    /// </summary>
    public void PrepareFallowstone(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var contents = GridEntities(grid);
        if (contents.Any(HasComp<WGFallowstoneBeaconComponent>))
            return;

        _meta.SetEntityName(grid, Loc.GetString("wg-codasite-fallowstone-name"));
        EnsureComp<WGSelfPoweredGridComponent>(grid);
        var air = EnsureComp<WGFixedAtmosphereComponent>(grid);
        air.Pressure = 101.3f;
        air.Temperature = 288f;
        air.OxygenPressure = 21.27f;
        EnsureComp<WGCodaHazardImmuneComponent>(grid);
        EnsureComp<Content.Server.Atmos.Components.GridAtmosphereComponent>(grid);
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(grid, gravity);

        // Never the people: whoever the map had living in it is gone.
        var furniture = new List<EntityCoordinates>();
        foreach (var uid in contents)
        {
            if (HasComp<MobStateComponent>(uid))
            {
                QueueDel(uid);
                continue;
            }

            var id = MetaData(uid).EntityPrototype?.ID;
            if (id != null && Transform(uid).ParentUid == grid
                && (id.Contains("Table", StringComparison.Ordinal) || id.Contains("Dresser", StringComparison.Ordinal)))
                furniture.Add(Transform(uid).Coordinates);
        }

        // The ground it stood on came with it: grass under and round the whole of it, out to a ragged edge. A home's
        // map can be in pieces that only its world's ground joined, so the slab is laid in one go and fills between them.
        var home = _map.GetAllTiles(grid, gridComp).Select(t => t.GridIndices).ToHashSet();
        var grass = new Tile(_tiles["FloorGrass"].TileId);
        var low = new Vector2i(home.Min(t => t.X), home.Min(t => t.Y));
        var high = new Vector2i(home.Max(t => t.X), home.Max(t => t.Y));
        var ground = new HashSet<Vector2i>();
        for (var x = low.X - FallowstoneGround; x <= high.X + FallowstoneGround; x++)
        {
            for (var y = low.Y - FallowstoneGround; y <= high.Y + FallowstoneGround; y++)
            {
                var next = new Vector2i(x, y);
                if (home.Contains(next))
                    continue;

                // How far outside the home's box it is; the edge wanders by a tile or two from place to place.
                var dx = Math.Max(Math.Max(low.X - x, x - high.X), 0);
                var dy = Math.Max(Math.Max(low.Y - y, y - high.Y), 0);
                var reach = FallowstoneGround - (Math.Abs(x * 7 + y * 13) % 5 == 0 ? 2 : 0) - Math.Abs(x + y) % 2 * 0.5f;
                if (dx * dx + dy * dy <= reach * reach)
                    ground.Add(next);
            }
        }

        // Only ground that joins the home edge to edge: a tile left on its own by the ragged edge would break off as
        // a grid of its own.
        var cardinals = new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) };
        var joined = new HashSet<Vector2i>();
        var frontier = new Queue<Vector2i>(home);
        while (frontier.TryDequeue(out var tile))
        {
            foreach (var step in cardinals)
            {
                var next = tile + step;
                if (ground.Contains(next) && joined.Add(next))
                    frontier.Enqueue(next);
            }
        }

        ground = joined;

        // A dock on a short jetty off the slab's eastern edge, on the row nearest the home's middle: it stands one
        // tile further east than anything else, so nothing of the slab is in a ship's way.
        var all = home.Concat(ground).ToHashSet();
        var middle = home.Aggregate(Vector2.Zero, (sum, t) => sum + (Vector2) t) / home.Count;
        var row = (int) MathF.Round(middle.Y);
        var onRow = all.Where(t => t.Y == row).ToList();
        Vector2i? berth = null;
        Vector2i? lamp = null;
        if (onRow.Count > 0)
        {
            var from = onRow.Max(t => t.X);
            var dockAt = new Vector2i(all.Max(t => t.X) + 1, row);
            for (var x = from + 1; x < dockAt.X; x++)
                ground.Add(new Vector2i(x, row));

            berth = dockAt;
            // Its lamp stands on the slab beside the jetty's foot, where there is ground for it.
            lamp = new[] { new Vector2i(from, row + 1), new Vector2i(from, row - 1) }
                .Where(t => ground.Contains(t)).Cast<Vector2i?>().FirstOrDefault();
        }

        _map.SetTiles(grid, gridComp, ground.Select(tile => (tile, grass)).ToList());
        if (berth is { } dockTile)
        {
            _map.SetTile(grid, gridComp, dockTile, new Tile(_tiles["Plating"].TileId));
            var dock = SpawnAttachedTo("AirlockGlassShuttle", _map.GridTileToLocal(grid, gridComp, dockTile));
            Transform(dock).LocalRotation = Angle.FromDegrees(90);
            if (lamp is { } lampTile)
                SpawnAttachedTo(FallowstoneLamp, _map.GridTileToLocal(grid, gridComp, lampTile));
        }

        all = home.Concat(ground).ToHashSet();

        // The colony's set stands out on the grass, to the west of the home.
        var west = ground.OrderBy(t => t.X).ThenBy(t => MathF.Abs(t.Y - middle.Y)).First() + new Vector2i(2, 0);
        SpawnAttachedTo(FallowstoneBeacon, _map.GridTileToLocal(grid, gridComp, all.Contains(west) && !home.Contains(west) ? west : ground.First()));

        // Its papers and the plans lie on its tables and dressers, one to each, or on the floor where it has too few.
        _random.Shuffle(furniture);
        var floor = _map.GridTileToLocal(grid, gridComp, new Vector2i((int) MathF.Round(middle.X), (int) MathF.Round(middle.Y)));
        var laid = 0;
        foreach (var proto in FallowstoneRecords.Append(FallowstonePlans))
        {
            SpawnAttachedTo(proto, laid < furniture.Count ? furniture[laid] : SafeSpot(floor.Offset(new Vector2(laid - furniture.Count, 0f))));
            laid++;
        }

        Log.Info($"Fallowstone: set {home.Count} tiles of {ToPrettyString(grid)} on {ground.Count} of ground, dock {(berth != null ? "placed" : "missing")}.");
    }
}
