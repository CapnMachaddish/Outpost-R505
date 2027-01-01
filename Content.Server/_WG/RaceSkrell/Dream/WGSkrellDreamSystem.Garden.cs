using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Shared._WG.FieldOfDreams;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.RaceSkrell.Dream;

/// <summary>The garden: a round island on a map of its own, made when a dream opens and deleted when it ends.</summary>
public sealed partial class WGSkrellDreamSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private const string FloorTile = "WGDreamFloor";
    private const string Edge = "WGSkrellDreamEdge";
    private const string Tree = "WGDreamTreeGreat";
    private const string Seat = "ChairWood";
    private const string Ball = "BeachBall";
    private const string Bloom = "WGSkrellDreamBloom";
    private const string Sparkle = "WGDreamGlow";

    /// <summary>How far the garden goes from its middle, in tiles, and how much of that is planted.</summary>
    private const int Radius = 10;
    private const float Planted = 8f;

    private void MakeGarden(Entity<WGSkrellDreamHostComponent> host)
    {
        var map = _map.CreateMap(out var mapId);
        var name = Loc.GetString("wg-shared-dream-place");
        _meta.SetEntityName(map, name);
        _map.SetAmbientLight(mapId, Color.White);
        EnsureComp<WGFieldOfDreamsMapComponent>(map); // the same soft light and colours, seen by the client

        var grid = _map.CreateGridEntity(mapId);
        _meta.SetEntityName(grid, name);
        RemComp<ImplicitRoofComponent>(grid); // every new grid gets one, and it shades the garden black
        EnsureComp<CleanupImmuneComponent>(grid);
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(grid, gravity);

        var floor = _tiles[FloorTile].TileId;
        var ground = new List<(Vector2i, Tile)>();
        var edge = new List<Vector2i>();
        for (var x = -Radius - 1; x <= Radius + 1; x++)
        {
            for (var y = -Radius - 1; y <= Radius + 1; y++)
            {
                var tile = new Vector2i(x, y);
                var away = tile.Length;
                if (away > Radius + 1)
                    continue;

                // The floor is one repeat of a honeycomb, laid by position.
                ground.Add((tile, new Tile(floor, 0, (byte) (Wrap(x, 4) + 4 * Wrap(y, 6)))));
                if (away > Radius - 0.5f)
                    edge.Add(tile);
            }
        }

        _map.SetTiles(grid, grid.Comp, ground);
        foreach (var tile in edge)
        {
            SpawnAttachedTo(Edge, Middle(grid, tile));
        }

        SpawnAttachedTo(Tree, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        foreach (var tile in new[] { new Vector2i(-2, 0), new Vector2i(2, 0), new Vector2i(0, -2), new Vector2i(-1, -2) })
        {
            SpawnAttachedTo(Seat, Middle(grid, tile));
        }

        SpawnAttachedTo(Ball, Middle(grid, new Vector2i(3, -3)));
        host.Comp.Map = map;
        host.Comp.Ground = grid;
        foreach (var (proto, at) in host.Comp.Garden)
        {
            SpawnAttachedTo(proto, new EntityCoordinates(grid, at));
        }
    }

    /// <summary>Lets a guest who comes for the first time this round leave something in the garden, for good.</summary>
    private void LeaveGift(Entity<WGSkrellDreamHostComponent> host, EntityUid ground)
    {
        if (host.Comp.Gifts.Count == 0)
            return;

        var proto = _random.Pick(host.Comp.Gifts);
        var at = FreeSpot(host.Comp.Garden);
        host.Comp.Garden.Add((proto, at));
        var place = new EntityCoordinates(ground, at);
        SpawnAttachedTo(proto, place);
        SpawnAttachedTo(Sparkle, place);
    }

    /// <summary>A spot that keeps clear of the tree, the seats and what was planted before, as far as there is room.</summary>
    private Vector2 FreeSpot(List<(EntProtoId Proto, Vector2 At)> garden)
    {
        var spot = Vector2.Zero;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            spot = _random.NextAngle().ToVec() * _random.NextFloat(3.5f, Planted);
            if (garden.All(plant => (plant.At - spot).Length() > 1.6f))
                break;
        }

        return spot;
    }

    private static int Wrap(int value, int span) => (value % span + span) % span;

    private static EntityCoordinates Middle(EntityUid grid, Vector2i tile)
    {
        return new EntityCoordinates(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));
    }
}
