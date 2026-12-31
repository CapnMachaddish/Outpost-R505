namespace Content.Server._WG.Shapes;

/// <summary>What a tile of planned land is.</summary>
public enum WGLandTile : byte
{
    /// <summary>Not land: water, rock or whatever the shape has around it.</summary>
    Outside,

    /// <summary>Open ground.</summary>
    Land,

    /// <summary>Ground where things grow thickly.</summary>
    Grove,

    /// <summary>Ground right at the edge of the land.</summary>
    Shore,

    /// <summary>The middle, which is always land and which the planner leaves plain.</summary>
    Core,

    /// <summary>Laid where the land leaves a gap between a gate and the core.</summary>
    Pass,
}

/// <summary>A square of land. Tiles are counted from the middle, so they run from -Half to Half - 1.</summary>
public sealed class WGLandPlan(int half)
{
    private readonly WGLandTile[] _tiles = new WGLandTile[half * 2 * half * 2];

    /// <summary>Tiles from the middle to the edge.</summary>
    public readonly int Half = half;

    public WGLandTile this[int x, int y]
    {
        get => _tiles[(y + Half) * Half * 2 + x + Half];
        internal set => _tiles[(y + Half) * Half * 2 + x + Half] = value;
    }

    public bool Contains(int x, int y) => x >= -Half && y >= -Half && x < Half && y < Half;

    /// <summary>The share of the square that is land.</summary>
    public float Share
    {
        get
        {
            var land = 0;
            foreach (var tile in _tiles)
            {
                if (tile != WGLandTile.Outside)
                    land++;
            }

            return (float) land / _tiles.Length;
        }
    }
}

/// <summary>
/// Works out from a number which tiles of a square are land. Needs no server and no map. Whatever the shape, the core is
/// land, every gate can be reached from it on foot, and at least a quarter of the square is land.
/// </summary>
public static class WGLandPlanner
{
    /// <summary>The least share of a square that has to be land.</summary>
    public const float LeastLand = 0.25f;

    /// <summary>How far land reaches beyond the core on every side, as a share of the half.</summary>
    private const float Apron = 0.09f;

    /// <summary>Tiles to either side of the middle of a pass, and around a gate.</summary>
    private const int PassHalf = 2;

    private const int GateHalf = 3;

    /// <summary>How often the land is laid anew when it is too little. The last time it grows until it is enough.</summary>
    private const int Tries = 12;

    /// <param name="rules">The shape. A tile is land if every rule says so.</param>
    /// <param name="shore">Whether the edge of the land is a shore.</param>
    /// <param name="half">Tiles from the middle to the edge.</param>
    /// <param name="core">Tiles from the middle to the edge of the core.</param>
    /// <param name="gates">Tiles that have to be land and in reach, counted from the middle.</param>
    public static WGLandPlan Plan(IReadOnlyList<WGLandRule> rules, bool shore, int seed, int half, int core, IReadOnlyList<Vector2i> gates)
    {
        var random = new Random(seed);
        for (var tries = 1; tries < Tries; tries++)
        {
            var plan = Lay(rules, shore, random, half, core, gates, false);
            if (plan.Share >= LeastLand)
                return plan;
        }

        return Lay(rules, shore, random, half, core, gates, true);
    }

    /// <param name="grow">Whether land that is too little spreads from where it is, or nearly is, until it is enough.</param>
    private static WGLandPlan Lay(IReadOnlyList<WGLandRule> rules, bool shore, Random random, int half, int core, IReadOnlyList<Vector2i> gates, bool grow)
    {
        var plan = new WGLandPlan(half);
        var side = half * 2;
        var depths = new float[side * side];
        var thickets = new float[side * side];
        var flipX = random.Next(2) == 0 ? -1 : 1;
        var flipY = random.Next(2) == 0 ? -1 : 1;
        var turned = random.Next(2) == 0;
        var broad = new Noise(random, 5);
        var fine = new Noise(random, 11);
        var groves = new Noise(random, 8);
        for (var y = -half; y < half; y++)
        for (var x = -half; x < half; x++)
        {
            var u = (x + 0.5f) / half * flipX;
            var v = (y + 0.5f) / half * flipY;
            if (turned)
                (u, v) = (v, u);

            var wide = broad.At(u, v);
            var small = fine.At(u, v);
            var inside = float.MaxValue;
            foreach (var rule in rules)
            {
                inside = MathF.Min(inside, rule.Inside(u, v, wide, small));
            }

            // Rough edges, and some land around the core whatever the shape.
            var at = (y + half) * side + x + half;
            depths[at] = MathF.Max(inside + wide * 0.11f + small * 0.05f, (float) core / half + Apron - MathF.Max(MathF.Abs(u), MathF.Abs(v)));
            thickets[at] = groves.At(u, v) + small * 0.5f;
        }

        var edge = grow ? MathF.Min(0, EdgeForLeast(depths)) : 0;
        for (var y = -half; y < half; y++)
        for (var x = -half; x < half; x++)
        {
            var at = (y + half) * side + x + half;
            var inside = depths[at] - edge;
            plan[x, y] = x >= -core && y >= -core && x < core && y < core ? WGLandTile.Core
                : inside <= 0 ? WGLandTile.Outside
                : shore && inside < 0.07f ? WGLandTile.Shore
                : thickets[at] > 0.22f ? WGLandTile.Grove
                : WGLandTile.Land;
        }

        foreach (var gate in gates)
        {
            Fill(plan, gate.X, gate.Y, GateHalf);
            LayPass(plan, random, gate);
        }

        return plan;
    }

    /// <summary>How deep the edge of the land has to lie for the least share of the tiles to be above it.</summary>
    private static float EdgeForLeast(float[] depths)
    {
        var sorted = (float[]) depths.Clone();
        Array.Sort(sorted);
        return MathF.BitDecrement(sorted[^(int) MathF.Ceiling(sorted.Length * LeastLand)]);
    }

    /// <summary>Joins a gate to the middle by a bent way, laid only where there is no land yet.</summary>
    private static void LayPass(WGLandPlan plan, Random random, Vector2i gate)
    {
        var length = MathF.Sqrt(gate.X * gate.X + gate.Y * gate.Y);
        if (length < 1)
            return;

        var bend = (random.NextSingle() - 0.5f) * plan.Half * 0.6f;
        var steps = (int) (length * 3);
        for (var i = 0; i <= steps; i++)
        {
            var left = 1f - (float) i / steps;
            var aside = MathF.Sin(left * MathF.PI) * bend / length;
            Fill(plan, (int) MathF.Round(gate.X * left - gate.Y * aside), (int) MathF.Round(gate.Y * left + gate.X * aside), PassHalf);
        }
    }

    private static void Fill(WGLandPlan plan, int x, int y, int half)
    {
        for (var j = y - half; j <= y + half; j++)
        for (var i = x - half; i <= x + half; i++)
        {
            if (plan.Contains(i, j) && plan[i, j] == WGLandTile.Outside)
                plan[i, j] = WGLandTile.Pass;
        }
    }

    /// <summary>Smooth noise from -1 to 1 over the square, with so many patches from side to side.</summary>
    private sealed class Noise
    {
        private readonly int _patches;
        private readonly float[] _values;

        public Noise(Random random, int patches)
        {
            _patches = patches;
            _values = new float[(patches + 2) * (patches + 2)];
            for (var i = 0; i < _values.Length; i++)
            {
                _values[i] = random.NextSingle() * 2 - 1;
            }
        }

        public float At(float u, float v)
        {
            var x = (u + 1) / 2 * _patches;
            var y = (v + 1) / 2 * _patches;
            var i = (int) x;
            var j = (int) y;
            var p = Smooth(x - i);
            var q = Smooth(y - j);
            var row = j * (_patches + 2) + i;
            var next = row + _patches + 2;
            var low = _values[row] * (1 - p) + _values[row + 1] * p;
            var high = _values[next] * (1 - p) + _values[next + 1] * p;
            return low * (1 - q) + high * q;
        }

        private static float Smooth(float t) => t * t * (3 - 2 * t);
    }
}
