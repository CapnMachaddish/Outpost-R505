using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Shared.Atmos;
using Content.Shared.Pinpointer;
using Robust.Client.Graphics;

namespace Content.Client._WG.AiSight;

/// <summary>
/// The lines of a ship's deck, made from its nav map. Each eight by eight tiles are kept until the map sends them or a
/// neighbour anew, so a frame only draws.
/// </summary>
public sealed class WGAiPlanMap
{
    private const int Size = SharedNavMapSystem.ChunkSize;

    /// <summary>How far a door's box stands off the edge of its tile.</summary>
    private const float DoorInset = 0.12f;

    private static readonly Vector2i[] Sides = { Vector2i.Up, Vector2i.Down, Vector2i.Right, Vector2i.Left };

    /// <summary>The nav map's bits, in the order of <see cref="Sides"/>.</summary>
    private static readonly AtmosDirection[] Bits =
        { AtmosDirection.North, AtmosDirection.South, AtmosDirection.East, AtmosDirection.West };

    private sealed class Piece
    {
        public readonly NavMapChunk?[] Made = new NavMapChunk?[Sides.Length + 1];
        public readonly List<Vector2> Floor = new();
        public readonly List<Vector2> Solid = new();
        public readonly List<Vector2> Walls = new();
        public readonly List<Vector2> Doors = new();
    }

    private readonly Dictionary<Vector2i, Piece> _pieces = new();
    private EntityUid _ship;

    /// <summary>What floor and wall are filled with: a wall far brighter than the floor, as the lines alone don't say which side is which.</summary>
    public static (Color Floor, Color Wall) Fills(WolfgateSkin skin) => (skin.GlassRaised, skin.EdgeLight);

    /// <summary>Draws the plan within a box on the ship. The handle's transform has to be the ship's.</summary>
    public void Draw(DrawingHandleWorld handle, EntityUid ship, NavMapComponent plan, Box2 area, WolfgateSkin skin)
    {
        if (_ship != ship)
        {
            _pieces.Clear();
            _ship = ship;
        }

        var (floor, wall) = Fills(skin);
        foreach (var (at, chunk) in plan.Chunks)
        {
            if (!area.Intersects(Box2.FromDimensions(at * Size, new Vector2(Size, Size))))
                continue;

            var piece = PieceOf(plan, at, chunk);
            Draw(handle, DrawPrimitiveTopology.TriangleList, piece.Floor, floor);
            Draw(handle, DrawPrimitiveTopology.TriangleList, piece.Solid, wall);
            Draw(handle, DrawPrimitiveTopology.LineList, piece.Walls, skin.Accent);
            Draw(handle, DrawPrimitiveTopology.LineList, piece.Doors, skin.AccentDim);
        }
    }

    private static void Draw(DrawingHandleWorld handle, DrawPrimitiveTopology topology, List<Vector2> points, Color color)
    {
        if (points.Count > 0)
            handle.DrawPrimitives(topology, points, color);
    }

    private Piece PieceOf(NavMapComponent plan, Vector2i at, NavMapChunk chunk)
    {
        if (!_pieces.TryGetValue(at, out var piece))
            _pieces[at] = piece = new Piece();

        // The nav map replaces a chunk whenever something in it changes.
        var same = ReferenceEquals(piece.Made[Sides.Length], chunk);
        piece.Made[Sides.Length] = chunk;
        for (var i = 0; i < Sides.Length; i++)
        {
            var near = plan.Chunks.GetValueOrDefault(at + Sides[i]);
            same &= ReferenceEquals(piece.Made[i], near);
            piece.Made[i] = near;
        }

        if (!same)
            Make(plan, at, chunk, piece);
        return piece;
    }

    private static void Make(NavMapComponent plan, Vector2i at, NavMapChunk chunk, Piece piece)
    {
        piece.Floor.Clear();
        piece.Solid.Clear();
        piece.Walls.Clear();
        piece.Doors.Clear();
        for (var x = 0; x < Size; x++)
        {
            // Floor and wall are filled in runs up a column. There is floor under a wall too, so the wall is asked about first.
            var run = 0;
            List<Vector2>? filled = null;
            for (var y = 0; y < Size; y++)
            {
                var tile = at * Size + new Vector2i(x, y);
                var data = chunk.TileData[SharedNavMapSystem.GetTileIndex(new Vector2i(x, y))];
                var fill = (data & SharedNavMapSystem.WallMask) == SharedNavMapSystem.WallMask ? piece.Solid
                    : (data & SharedNavMapSystem.FloorMask) != 0 ? piece.Floor
                    : null;
                if (fill != filled)
                {
                    if (filled != null)
                        AddFill(filled, tile.X, tile.Y - run, run);
                    filled = fill;
                    run = 0;
                }

                run++;

                AddWall(plan, tile, data, piece.Walls);
                AddDoor(tile, data, piece.Doors);
            }

            if (filled != null)
                AddFill(filled, at.X * Size + x, (at.Y + 1) * Size - run, run);
        }
    }

    private static void AddFill(List<Vector2> fill, int x, int y, int height)
    {
        var low = new Vector2(x, y);
        var high = new Vector2(x + 1, y + height);
        fill.Add(low);
        fill.Add(new Vector2(high.X, low.Y));
        fill.Add(high);
        fill.Add(low);
        fill.Add(high);
        fill.Add(new Vector2(low.X, high.Y));
    }

    /// <summary>The outline of a wall where no wall goes on, or the edge a thin window stands on.</summary>
    private static void AddWall(NavMapComponent plan, Vector2i tile, int data, List<Vector2> walls)
    {
        var wall = data & SharedNavMapSystem.WallMask;
        if (wall == 0)
            return;

        for (var i = 0; i < Sides.Length; i++)
        {
            var draw = wall == SharedNavMapSystem.WallMask
                ? (At(plan, tile + Sides[i]) & SharedNavMapSystem.WallMask) != SharedNavMapSystem.WallMask
                : (wall >> (int) NavMapChunkType.Wall & (int) Bits[i]) != 0;
            if (draw)
                AddEdge(tile, Sides[i], 0f, walls);
        }
    }

    private static void AddDoor(Vector2i tile, int data, List<Vector2> doors)
    {
        var door = data & SharedNavMapSystem.AirlockMask;
        if (door == 0)
            return;

        for (var i = 0; i < Sides.Length; i++)
        {
            if ((door >> (int) NavMapChunkType.Airlock & (int) Bits[i]) != 0)
                AddEdge(tile, Sides[i], DoorInset, doors);
        }
    }

    private static void AddEdge(Vector2i tile, Vector2i side, float inset, List<Vector2> lines)
    {
        var centre = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        var half = 0.5f - inset;
        var outward = new Vector2(side.X, side.Y) * half;
        var along = new Vector2(-side.Y, side.X) * half;
        lines.Add(centre + outward - along);
        lines.Add(centre + outward + along);
    }

    private static int At(NavMapComponent plan, Vector2i tile)
    {
        return plan.Chunks.TryGetValue(SharedMapSystem.GetChunkIndices(tile, Size), out var chunk)
            ? chunk.TileData[SharedNavMapSystem.GetTileIndex(SharedMapSystem.GetChunkRelative(tile, Size))]
            : 0;
    }
}
