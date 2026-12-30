using System.Linq;
using System.Numerics;
using Content.Shared._WG.FieldOfDreams;
using Content.Shared.Sprite;
using Robust.Shared.Map;

namespace Content.Server._WG.FieldOfDreams;

// The Field's ground plan: a honeycomb. Each cell is a hexagon four tiles across and four up with its points at top
// and bottom; rows are three tiles apart and every other row is set two tiles across. Some cells are raised blocks and
// the rest is open ground, all of it joined up, planted and marked by what the round's seed makes of each cell.
public sealed partial class WGFieldOfDreamsSystem
{
    public const int CellWide = 4;
    public const int RowHigh = 3;

    /// <summary>Cells across and up in the part that is walked: what the wrap repeats.</summary>
    public const int Columns = SpanX / CellWide;
    public const int Rows = SpanY / RowHigh;

    /// <summary>How far a raised block's front face stands below it, in tiles. Its collider takes that in.</summary>
    public const float Rise = 0.75f;

    /// <summary>The share of cells that start out raised, before ground cut off from the rest is filled in.</summary>
    private const float RaisedShare = 0.3f;

    private const string Glow = "WGDreamGlow";
    private const string GlowBlue = "WGDreamGlowBlue";
    private const string GlowPale = "WGDreamGlowPale";

    private static readonly string[] Tops = { "WGDreamHexPlain", "WGDreamHexRing", "WGDreamHexGlass", "WGDreamHexBrick", "WGDreamHexVent" };
    private static readonly int[] TopWeights = { 50, 16, 12, 11, 11 };

    // The kinds of tree, how often a stand is of each, and the light it gives.
    private static readonly (string Tree, int Weight, string Glow)[] Trees =
    {
        ("WGDreamTree", 38, Glow),
        ("WGDreamTreeGreat", 5, Glow),
        ("WGDreamTreeSpire", 14, Glow),
        ("WGDreamTreeWillow", 14, GlowBlue),
        ("WGDreamTreePale", 12, GlowPale),
        ("WGDreamTreeBare", 10, GlowPale),
    };

    private static readonly string[] Undergrowth = { "WGDreamTuft", "WGDreamReed", "WGDreamFlowers", "WGDreamMoss", "WGDreamFern", "WGDreamTuft" };

    // Where the trees of a stand are set in their cell, from its middle.
    private static readonly Vector2[] Stand = { new(-0.6f, 0f), new(0.6f, -0.5f), new(0f, -1.1f) };

    private readonly bool[,] _raised = new bool[Columns, Rows];

    /// <summary>The cell a point on the Field is in.</summary>
    public static Vector2i CellAt(Vector2 point)
    {
        // A band three tiles high holds the upright part of one row's hexagons and, below that, the zigzag where
        // they meet the points of the row under them.
        var row = (int) MathF.Floor(point.Y / RowHigh);
        var cell = new Vector2i((int) MathF.Floor((point.X - Shift(row)) / CellWide), row);
        var from = point - Centre(cell);
        if (MathF.Abs(from.Y) <= 2f - MathF.Abs(from.X) / 2f)
            return cell;

        row--;
        return new Vector2i((int) MathF.Floor((point.X - Shift(row)) / CellWide), row);
    }

    /// <summary>The middle of a cell, in tiles.</summary>
    public static Vector2 Centre(Vector2i cell)
    {
        return new Vector2(cell.X * CellWide + 2 + Shift(cell.Y), cell.Y * RowHigh + 2);
    }

    /// <summary>The cell beyond one of a cell's six sides, numbered as <see cref="WGDreamHexVisuals"/>.</summary>
    public static Vector2i Neighbour(Vector2i cell, int side)
    {
        var odd = cell.Y & 1;
        return side switch
        {
            0 => new Vector2i(cell.X + odd, cell.Y + 1),
            1 => new Vector2i(cell.X + 1, cell.Y),
            2 => new Vector2i(cell.X + odd, cell.Y - 1),
            3 => new Vector2i(cell.X + odd - 1, cell.Y - 1),
            4 => new Vector2i(cell.X - 1, cell.Y),
            _ => new Vector2i(cell.X + odd - 1, cell.Y + 1),
        };
    }

    /// <summary>Whether a cell is a raised block. Every copy of a cell across the wrap is the same.</summary>
    public bool IsRaised(Vector2i cell)
    {
        var (column, row) = Repeat(cell);
        return _raised[column, row];
    }

    /// <summary>Whether a point is inside a raised block or the face under it.</summary>
    public bool Blocked(Vector2 point)
    {
        return IsRaised(CellAt(point)) || IsRaised(CellAt(point + new Vector2(0f, Rise)));
    }

    /// <summary>Whether a tile is open ground from its middle most of the way to each corner: somewhere to stand.</summary>
    public bool Open(Vector2i tile)
    {
        var middle = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        return !Blocked(middle)
            && !Blocked(middle + new Vector2(-0.42f, -0.42f)) && !Blocked(middle + new Vector2(0.42f, -0.42f))
            && !Blocked(middle + new Vector2(-0.42f, 0.42f)) && !Blocked(middle + new Vector2(0.42f, 0.42f));
    }

    private static int Shift(int row) => (row & 1) == 0 ? 0 : 2;

    private static (int Column, int Row) Repeat(Vector2i cell)
    {
        return (((cell.X % Columns) + Columns) % Columns, ((cell.Y % Rows) + Rows) % Rows);
    }

    /// <summary>The same number for a cell and for every copy of it across the wrap, different each round.</summary>
    private int Hash(Vector2i cell, int salt)
    {
        var (column, row) = Repeat(cell);
        unchecked
        {
            var hash = (uint) (column * 73856093) ^ (uint) (row * 19349663) ^ (uint) (salt * 83492791) ^ (uint) _seed;
            hash ^= hash >> 13;
            hash *= 0x5bd1e995;
            hash ^= hash >> 15;
            return (int) (hash & 0x7fffffff);
        }
    }

    /// <summary>From 0 up to 1, as <see cref="Hash"/>.</summary>
    private float Unit(Vector2i cell, int salt) => Hash(cell, salt) % 10000 / 10000f;

    private static T Weighted<T>(int roll, IReadOnlyList<T> of, Func<T, int> weight)
    {
        roll %= of.Sum(weight);
        foreach (var one in of)
        {
            roll -= weight(one);
            if (roll < 0)
                return one;
        }

        return of[0];
    }

    /// <summary>
    /// Decides which cells are raised: in clumps, so they make platforms and leave glades, and never so as to cut one
    /// stretch of ground off from another.
    /// </summary>
    private void LayOut()
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            // Each cell's own number, and something of its neighbours', so a high one tends to sit among high ones:
            // blocks come in twos and threes, not one great slab.
            var smooth = new float[Columns, Rows];
            var all = new List<float>();
            for (var column = 0; column < Columns; column++)
            {
                for (var row = 0; row < Rows; row++)
                {
                    var cell = new Vector2i(column, row);
                    var sum = Unit(cell, attempt) * 4f;
                    for (var side = 0; side < 6; side++)
                        sum += Unit(Neighbour(cell, side), attempt);

                    smooth[column, row] = sum;
                    all.Add(sum);
                }
            }

            all.Sort();
            var cut = all[(int) (all.Count * (1f - RaisedShare))];
            for (var column = 0; column < Columns; column++)
            {
                for (var row = 0; row < Rows; row++)
                    _raised[column, row] = smooth[column, row] > cut;
            }

            // The largest stretch of open ground stays; any other is filled in, so everywhere can be walked to.
            var seen = new HashSet<Vector2i>();
            var largest = new HashSet<Vector2i>();
            for (var column = 0; column < Columns; column++)
            {
                for (var row = 0; row < Rows; row++)
                {
                    var start = new Vector2i(column, row);
                    if (_raised[column, row] || !seen.Add(start))
                        continue;

                    var stretch = new HashSet<Vector2i> { start };
                    var frontier = new Queue<Vector2i>();
                    frontier.Enqueue(start);
                    while (frontier.TryDequeue(out var cell))
                    {
                        for (var side = 0; side < 6; side++)
                        {
                            var (c, r) = Repeat(Neighbour(cell, side));
                            var next = new Vector2i(c, r);
                            if (_raised[c, r] || !seen.Add(next))
                                continue;

                            stretch.Add(next);
                            frontier.Enqueue(next);
                        }
                    }

                    if (stretch.Count > largest.Count)
                        largest = stretch;
                }
            }

            for (var column = 0; column < Columns; column++)
            {
                for (var row = 0; row < Rows; row++)
                    _raised[column, row] = !largest.Contains(new Vector2i(column, row));
            }

            // Mostly ground, or it is laid out again.
            if (largest.Count * 2 >= Columns * Rows)
                return;
        }
    }

    /// <summary>Raises the blocks, and plants and marks the ground, over the whole grid. Returns how many blocks.</summary>
    private int Build(EntityUid grid)
    {
        var blocks = 0;
        var wide = SpanX + Margin * 2;
        var high = SpanY + Margin * 2;
        for (var row = 0; row * RowHigh + 4 <= high; row++)
        {
            for (var column = 0; ; column++)
            {
                var cell = new Vector2i(column, row);
                var centre = Centre(cell);
                if (centre.X + 2 > wide)
                    break;

                // Only where the whole of it, face and all, is over the floor.
                if (centre.Y - 2 - Rise < 0)
                    continue;

                if (IsRaised(cell))
                {
                    Raise(grid, cell, centre);
                    blocks++;
                }
                else
                {
                    Plant(grid, cell, centre);
                }
            }
        }

        return blocks;
    }

    private void Raise(EntityUid grid, Vector2i cell, Vector2 centre)
    {
        // Nothing grows on a block: what is planted is on open ground.
        var top = Weighted(Hash(cell, 20), Enumerable.Range(0, Tops.Length).ToList(), i => TopWeights[i]);
        var block = SpawnAttachedTo(Tops[top], new EntityCoordinates(grid, centre));
        for (var side = 0; side < 6; side++)
            _appearance.SetData(block, (WGDreamHexVisuals) side, !IsRaised(Neighbour(cell, side)));
    }

    private void Plant(EntityUid grid, Vector2i cell, Vector2 centre)
    {
        var kind = Hash(cell, 50) % 100;
        // Most ground is bare, or has a tuft on it.
        var tufts = Hash(cell, 51) % 3 == 0 ? 1 : 0;
        // A tree's crown is drawn over whatever stands behind it, and the face of a block above lies over the top of
        // this cell: trees and marked ground go only where both cells behind are open too.
        if ((kind < 24 || kind is >= 40 and < 60) && (IsRaised(Neighbour(cell, 0)) || IsRaised(Neighbour(cell, 5))))
            kind = 99;

        if (kind < 13)
        {
            // A stand of one kind of tree, and the light it gives.
            var trees = Weighted(Hash(cell, 52), Trees, t => t.Weight);
            var count = 2 + Hash(cell, 53) % 2;
            for (var i = 0; i < count; i++)
                Put(grid, trees.Tree, centre + Stand[i] + Jitter(cell, 60 + i * 2, 0.2f), Hash(cell, 70 + i));

            SpawnAttachedTo(trees.Glow, new EntityCoordinates(grid, centre));
            tufts = 1;
        }
        else if (kind < 24)
        {
            // One tree alone, sometimes with a sapling beside it.
            var tree = Weighted(Hash(cell, 52), Trees, t => t.Weight);
            Put(grid, tree.Tree, centre + Jitter(cell, 60, 0.3f) + new Vector2(0f, -0.5f), Hash(cell, 70));
            if (Hash(cell, 54) % 3 == 0)
                Put(grid, "WGDreamSapling", centre + new Vector2(Hash(cell, 55) % 2 == 0 ? -1.1f : 1.1f, -0.7f), Hash(cell, 71));

            SpawnAttachedTo(tree.Glow, new EntityCoordinates(grid, centre));
        }
        else if (kind < 34)
        {
            // A meadow.
            var count = 3 + Hash(cell, 53) % 3;
            for (var i = 0; i < count; i++)
                Put(grid, Undergrowth[Hash(cell, 80 + i) % Undergrowth.Length], centre + Spot(cell, 100 + i * 2), Hash(cell, 130 + i));

            tufts = 0;
        }
        else if (kind < 40)
        {
            // A thicket, all of one colour.
            var bush = Hash(cell, 52) % 2 == 0 ? "WGDreamBlueBush" : "WGDreamPinkBush";
            var count = 2 + Hash(cell, 53) % 2;
            for (var i = 0; i < count; i++)
                Put(grid, i % 3 == 2 ? "WGDreamFern" : bush, centre + Spot(cell, 100 + i * 2), Hash(cell, 130 + i));
        }
        else if (kind < 60)
        {
            // Ground somebody marked out.
            var mark = (kind - 40) switch
            {
                < 5 => "WGDreamGroundBricks",
                < 12 => "WGDreamGroundOutline",
                < 16 => "WGDreamGroundInset",
                _ => "WGDreamGroundStones",
            };
            SpawnAttachedTo(mark, new EntityCoordinates(grid, centre));
            tufts = 0;
        }

        for (var i = 0; i < tufts; i++)
            Put(grid, Hash(cell, 150 + i) % 4 == 0 ? "WGDreamMoss" : "WGDreamTuft", centre + Spot(cell, 160 + i * 2), Hash(cell, 170 + i));
    }

    /// <summary>
    /// Somewhere in the middle of an open cell, from its middle: far enough in that a plant a tile across is clear of
    /// every side, and of the face of any block standing above it.
    /// </summary>
    private Vector2 Spot(Vector2i cell, int salt)
    {
        return new Vector2((Unit(cell, salt) * 2f - 1f) * 1.2f, -0.8f + Unit(cell, salt + 1) * 0.8f);
    }

    private Vector2 Jitter(Vector2i cell, int salt, float by)
    {
        return new Vector2(Unit(cell, salt) * 2f - 1f, Unit(cell, salt + 1) * 2f - 1f) * by;
    }

    /// <summary>
    /// Sets a tree or a plant down. Which of its kind's shapes it takes is chosen here and not by chance, so the same
    /// one stands on both sides of the wrap.
    /// </summary>
    private void Put(EntityUid grid, string proto, Vector2 at, int pick)
    {
        var uid = SpawnAttachedTo(proto, new EntityCoordinates(grid, at));
        if (!TryComp<RandomSpriteComponent>(uid, out var sprite) || sprite.Available.Count == 0)
            return;

        foreach (var (layer, states) in sprite.Available[0])
        {
            var names = states.Keys.Order(StringComparer.Ordinal).ToList();
            sprite.Selected[layer] = (names[pick % names.Count], null);
        }

        Dirty(uid, sprite);
    }
}
