namespace Content.Server._WG.TrenchWar;

/// <summary>What the trench plan puts on one tile.</summary>
public enum WGTrenchCell : byte
{
    /// <summary>A trench's floor.</summary>
    Floor,

    /// <summary>A dugout's floor, under a roof.</summary>
    Dugout,

    /// <summary>The earth bank beside a trench: a wall.</summary>
    Bank,

    /// <summary>A fire bay's sandbags: cover that is shot over.</summary>
    Bags,

    /// <summary>A wire belt.</summary>
    Wire,

    /// <summary>Open mud kept clear: a way out of a trench, or a lane through the wire.</summary>
    Gap,
}

/// <summary>A place in a trench where a soldier stands, and which way the enemy is.</summary>
public readonly record struct WGTrenchPost(Vector2i Tile, Vector2i Facing);

/// <summary>One side's works: where its men stand to, go over, gather and shelter.</summary>
public sealed class WGTrenchSide
{
    /// <summary>Places behind the fire trench's sandbags, facing no-man's-land.</summary>
    public readonly List<WGTrenchPost> FireSteps = new();

    /// <summary>Trench tiles just inside each gap in the fire trench's bank, where a wave goes over.</summary>
    public readonly List<WGTrenchPost> Ports = new();

    /// <summary>Points along the reserve trench, out of sight of the front: where reliefs gather.</summary>
    public readonly List<Vector2i> Rear = new();

    /// <summary>Points along the support trench.</summary>
    public readonly List<Vector2i> Support = new();

    /// <summary>The middle of each dugout.</summary>
    public readonly List<Vector2i> Dugouts = new();
}

/// <summary>A whole world's trenches: every tile the works take, and what each side holds.</summary>
public sealed class WGTrenchPlan
{
    public readonly Dictionary<Vector2i, WGTrenchCell> Cells = new();

    /// <summary>The side on the low side of the front, and the side on the high side.</summary>
    public readonly WGTrenchSide[] Sides = { new(), new() };

    /// <summary>The middle of no-man's-land, a point every eight tiles along the front.</summary>
    public readonly List<Vector2i> Front = new();

    /// <summary>Whether the front runs east to west; otherwise north to south.</summary>
    public bool Horizontal;

    /// <summary>Which of the two sides a tile lies on: 0 or 1.</summary>
    public int SideOf(Vector2i tile)
    {
        var (u, v) = Horizontal ? (tile.X, tile.Y) : (tile.Y, tile.X);
        return v < FrontAt(u) ? 0 : 1;
    }

    /// <summary>How far a tile is from the middle of no-man's-land, measured across the front.</summary>
    public float Depth(Vector2i tile)
    {
        var (u, v) = Horizontal ? (tile.X, tile.Y) : (tile.Y, tile.X);
        return MathF.Abs(v - FrontAt(u));
    }

    /// <summary>Where the middle of no-man's-land lies, across the front, at a point along it.</summary>
    public float FrontAt(int u)
    {
        return A1 * MathF.Sin(u * W1 + P1) + A2 * MathF.Sin(u * W2 + P2);
    }

    /// <summary>Half the width of no-man's-land at a point along the front.</summary>
    public float HalfWidth(int u)
    {
        return 13f + 4f * MathF.Sin(u * W3 + P3);
    }

    public float A1, W1, P1, A2, W2, P2, W3, P3;
}

/// <summary>
/// Lays out a trench world from a seed: a winding front with fire, support and reserve trenches either side, joined by
/// communication trenches, with saps, dugouts, spurs, wire and broken older lines behind. Every line is traversed.
/// </summary>
public static class WGTrenchPlanner
{
    /// <summary>How far behind the edge of no-man's-land each line runs: fire, support, reserve, then the old lines.</summary>
    private static readonly int[] Offsets = { 2, 16, 36, 60, 84, 110, 138, 168, 200 };

    /// <summary>Each line's traverses: how often it steps, for how long it runs straight, and how far it steps back.</summary>
    private static readonly (int Period, int Bay, int Depth)[] Traverses = { (12, 8, 3), (16, 11, 3), (20, 14, 3), (18, 12, 3) };

    private const int Fire = 0;
    private const int SupportLine = 1;
    private const int Reserve = 2;

    /// <summary>The trench's width, in tiles.</summary>
    private const int Width = 2;

    public static WGTrenchPlan Plan(int seed, int radius)
    {
        var random = new Random(seed);
        var plan = new WGTrenchPlan
        {
            Horizontal = random.Next(2) == 0,
            A1 = Range(random, 14f, 22f),
            W1 = MathF.Tau / Range(random, 150f, 230f),
            P1 = Range(random, 0f, MathF.Tau),
            A2 = Range(random, 4f, 8f),
            W2 = MathF.Tau / Range(random, 50f, 80f),
            P2 = Range(random, 0f, MathF.Tau),
            W3 = MathF.Tau / Range(random, 90f, 140f),
            P3 = Range(random, 0f, MathF.Tau),
        };

        // Everything is worked out along the front (u) and across it (v), and turned to the world's axes as it is laid.
        var cells = new Dictionary<(int U, int V), WGTrenchCell>();
        var reach = radius - 5;
        var limit = reach * reach;
        bool Inside(int u, int v) => u * u + v * v < limit;

        void Carve(int u, int v, WGTrenchCell cell = WGTrenchCell.Floor)
        {
            if (Inside(u, v))
                cells[(u, v)] = cell;
        }

        for (var side = 0; side < 2; side++)
        {
            var sign = side == 0 ? -1 : 1;
            var works = plan.Sides[side];
            var lines = new List<Line>();
            for (var k = 0; k < Offsets.Length && Offsets[k] < radius + 40; k++)
            {
                var traverse = Traverses[Math.Min(k, Traverses.Length - 1)];
                lines.Add(new Line
                {
                    Offset = Offsets[k],
                    Period = traverse.Period,
                    Bay = traverse.Bay,
                    Depth = traverse.Depth,
                    Phase = random.Next(traverse.Period),
                    Wobble = k == Fire ? 0f : 3f,
                    WobbleRate = MathF.Tau / Range(random, 70f, 120f),
                    WobblePhase = Range(random, 0f, MathF.Tau),
                    // The three working lines are whole; the old ones behind them survive in stretches.
                    Broken = k > Reserve,
                    BreakRate = MathF.Tau / Range(random, 110f, 190f),
                    BreakPhase = Range(random, 0f, MathF.Tau),
                });
            }

            // Where a line's front edge runs at a point along the front, and whether the line is there at all.
            int EdgeOf(Line line, int u)
            {
                var from = plan.FrontAt(u) + sign * (plan.HalfWidth(u) + line.Offset + line.Wobble * MathF.Sin(u * line.WobbleRate + line.WobblePhase));
                var step = (u + line.Phase + 4096 * line.Period) % line.Period < line.Bay ? 0 : line.Depth;
                return (int) MathF.Round(from) + sign * step;
            }

            bool Stands(Line line, int u) => !line.Broken || MathF.Sin(u * line.BreakRate + line.BreakPhase) > -0.15f;

            // The first point at or a little way along from one where something fits.
            int? Seek(int from, Func<int, bool> fits)
            {
                for (var tried = from; tried < from + 14 && tried < reach; tried++)
                {
                    if (fits(tried))
                        return tried;
                }

                return null;
            }
            bool InBay(Line line, int u) => (u + line.Phase + 4096 * line.Period) % line.Period < line.Bay;

            // The lines themselves, joined up where they step.
            foreach (var line in lines)
            {
                int? last = null;
                for (var u = -reach; u <= reach; u++)
                {
                    if (!Stands(line, u))
                    {
                        last = null;
                        continue;
                    }

                    var edge = EdgeOf(line, u);
                    for (var w = 0; w < Width; w++)
                    {
                        Carve(u, edge + sign * w);
                    }

                    if (last is { } before && before != edge)
                    {
                        var low = Math.Min(before, edge);
                        var high = Math.Max(before, edge) + sign * (Width - 1);
                        for (var v = Math.Min(low, high); v <= Math.Max(low, high); v++)
                        {
                            Carve(u, v);
                            Carve(u - 1, v);
                        }
                    }

                    last = edge;
                }
            }

            // Communication trenches from each line back to the next, zigzagging so no shot runs their length.
            for (var k = 0; k + 1 < lines.Count; k++)
            {
                var near = lines[k];
                var far = lines[k + 1];
                var wide = k < Reserve ? Width : 1;
                for (var u = -reach + random.Next(8, 30); u < reach; u += random.Next(22, 40))
                {
                    if (!Stands(near, u) || !Stands(far, u))
                        continue;

                    var v = EdgeOf(near, u) + sign * Width;
                    var drift = 0;
                    var lean = random.Next(2) == 0 ? 1 : -1;
                    // Runs until it meets the far line where the drift has brought it, however that line steps there.
                    for (var i = 0; i < 96 && sign * (EdgeOf(far, u + drift) - v) >= 0; i++, v += sign)
                    {
                        // Three across, one along; the lean turns every nine, which makes the zigzag.
                        var before = drift;
                        if (i % 3 == 2)
                        {
                            drift += lean;
                            if (Math.Abs(drift) >= 3)
                                lean = -lean;
                        }

                        for (var w = 0; w < wide; w++)
                        {
                            Carve(u + drift + w, v);
                            // Both columns on the row where it shifts, so the corner is never a diagonal squeeze.
                            Carve(u + before + w, v);
                        }
                    }
                }
            }

            // Dead-end spurs off the lines behind the fire trench: wrong turns.
            for (var k = SupportLine; k < lines.Count; k++)
            {
                var line = lines[k];
                for (var u = -reach + random.Next(10, 40); u < reach; u += random.Next(30, 52))
                {
                    if (!Stands(line, u) || !InBay(line, u))
                        continue;

                    var v = EdgeOf(line, u) + sign * Width;
                    var length = random.Next(4, 9);
                    for (var i = 0; i < length; i++)
                    {
                        Carve(u, v + sign * i);
                    }

                    var turn = random.Next(2) == 0 ? 1 : -1;
                    var along = random.Next(3, 7);
                    for (var i = 0; i <= along; i++)
                    {
                        Carve(u + turn * i, v + sign * (length - 1));
                    }
                }
            }

            // Dugouts behind the support and reserve trenches: a doorway and a room.
            for (var k = SupportLine; k <= Reserve && k < lines.Count; k++)
            {
                var line = lines[k];
                for (var at = -reach + random.Next(6, 26); at < reach; at += random.Next(26, 44))
                {
                    // The first spot along from here where the trench runs straight past the whole room.
                    var u = Seek(at, tried => InBay(line, tried) && InBay(line, tried + 3)
                        && EdgeOf(line, tried) == EdgeOf(line, tried + 3) && EdgeOf(line, tried) == EdgeOf(line, tried + 1)
                        && Inside(tried, EdgeOf(line, tried) + sign * (Width + 4))
                        && Inside(tried + 3, EdgeOf(line, tried) + sign * (Width + 4)));
                    if (u == null)
                        continue;

                    var back = EdgeOf(line, u.Value + 1) + sign * Width;
                    Carve(u.Value + 1, back, WGTrenchCell.Dugout);
                    for (var du = 0; du < 4; du++)
                    for (var dv = 1; dv <= 3; dv++)
                    {
                        Carve(u.Value + du, back + sign * dv, WGTrenchCell.Dugout);
                    }

                    works.Dugouts.Add(Tile(plan, u.Value + 1, back + sign * 2));
                }
            }

            // Saps from the fire trench out into no-man's-land, each ending in a listening post.
            var fire = lines[Fire];
            var saps = new List<int>();
            for (var at = -reach + random.Next(12, 40); at < reach; at += random.Next(34, 60))
            {
                if (Seek(at, tried => InBay(fire, tried) && InBay(fire, tried + 1) && EdgeOf(fire, tried) == EdgeOf(fire, tried + 1)
                        && Inside(tried, EdgeOf(fire, tried))) is not { } u)
                    continue;

                var edge = EdgeOf(fire, u);
                var length = Math.Max(4, (int) (plan.HalfWidth(u) * 0.45f));
                for (var i = 1; i <= length; i++)
                {
                    // One dogleg half way out.
                    Carve(u + (i > length / 2 ? 1 : 0), edge - sign * i);
                    if (i == length / 2)
                        Carve(u + 1, edge - sign * i);
                }

                for (var du = 0; du < 2; du++)
                for (var dv = 1; dv <= 2; dv++)
                {
                    Carve(u + du, edge - sign * (length + dv));
                }

                saps.Add(u);
            }

            // Ways over the top: gaps in the fire trench's front bank, clear of the saps.
            var ports = new List<int>();
            for (var at = -reach + random.Next(6, 20); at < reach; at += random.Next(16, 26))
            {
                if (Seek(at, tried => InBay(fire, tried) && InBay(fire, tried + 1) && EdgeOf(fire, tried) == EdgeOf(fire, tried + 1)
                        && !saps.Exists(sap => Math.Abs(sap - tried) < 4) && Inside(tried, EdgeOf(fire, tried))
                        && Inside(tried + 1, EdgeOf(fire, tried) - sign * 3)) is not { } u)
                    continue;

                var edge = EdgeOf(fire, u);

                for (var du = 0; du < 2; du++)
                {
                    Carve(u + du, edge - sign, WGTrenchCell.Gap);
                    Carve(u + du, edge - sign * 2, WGTrenchCell.Gap);
                }

                ports.Add(u);
                works.Ports.Add(Post(plan, u, edge, -sign));
            }

            // Wire in front of the fire trench, two tiles deep, with lanes at the ports and breaks where it was shelled.
            var wireRate = Range(random, 0.17f, 0.25f);
            var wirePhase = Range(random, 0f, MathF.Tau);
            for (var u = -reach; u <= reach; u++)
            {
                if (ports.Exists(port => u >= port - 1 && u <= port + 2) || MathF.Sin(u * wireRate + wirePhase) > 0.72f)
                    continue;

                var from = (int) MathF.Round(plan.FrontAt(u) + sign * (plan.HalfWidth(u) + fire.Offset));
                for (var dv = 4; dv <= 5; dv++)
                {
                    var at = (u, from - sign * dv);
                    if (Inside(at.Item1, at.Item2) && !cells.ContainsKey(at))
                        cells[at] = WGTrenchCell.Wire;
                }
            }

            // Where the men stand: the fire step behind each bay's sandbags, and points along the lines behind.
            for (var u = -reach; u <= reach; u++)
            {
                var bay = (u + fire.Phase + 4096 * fire.Period) % fire.Period;
                var edge = EdgeOf(fire, u);
                if (bay is >= 2 and <= 5 && Stands(fire, u) && Inside(u, edge) && Inside(u, edge - sign)
                    && !ports.Exists(port => u >= port - 1 && u <= port + 2)
                    && !saps.Exists(sap => u >= sap - 1 && u <= sap + 2))
                {
                    cells[(u, edge - sign)] = WGTrenchCell.Bags;
                    works.FireSteps.Add(Post(plan, u, edge, -sign));
                }

                if (u % 16 != 0)
                    continue;

                if (lines.Count > SupportLine && Inside(u, EdgeOf(lines[SupportLine], u)))
                    works.Support.Add(Tile(plan, u, EdgeOf(lines[SupportLine], u)));
                if (lines.Count > Reserve && Inside(u, EdgeOf(lines[Reserve], u)))
                    works.Rear.Add(Tile(plan, u, EdgeOf(lines[Reserve], u)));
            }

            // The listening posts' sandbags, on the three sides that face out.
            foreach (var sap in saps)
            {
                var edge = EdgeOf(fire, sap);
                var length = Math.Max(4, (int) (plan.HalfWidth(sap) * 0.45f));
                for (var du = -1; du <= 2; du++)
                {
                    Bag(cells, (sap + du, edge - sign * (length + 3)), Inside);
                }

                for (var dv = 1; dv <= 2; dv++)
                {
                    Bag(cells, (sap - 1, edge - sign * (length + dv)), Inside);
                    Bag(cells, (sap + 2, edge - sign * (length + dv)), Inside);
                }
            }
        }

        // The banks: everything beside a floor that is not itself part of the works. Wire gives way to a bank.
        var floors = new List<(int U, int V)>();
        foreach (var (at, cell) in cells)
        {
            if (cell is WGTrenchCell.Floor or WGTrenchCell.Dugout)
                floors.Add(at);
        }

        foreach (var (u, v) in floors)
        {
            for (var du = -1; du <= 1; du++)
            for (var dv = -1; dv <= 1; dv++)
            {
                var at = (u + du, v + dv);
                if ((du == 0 && dv == 0) || at.Item1 * at.Item1 + at.Item2 * at.Item2 >= radius * radius)
                    continue;

                if (!cells.TryGetValue(at, out var cell) || cell == WGTrenchCell.Wire)
                    cells[at] = WGTrenchCell.Bank;
            }
        }

        foreach (var ((u, v), cell) in cells)
        {
            plan.Cells[plan.Horizontal ? new Vector2i(u, v) : new Vector2i(v, u)] = cell;
        }

        for (var u = -reach; u <= reach; u += 8)
        {
            var v = (int) MathF.Round(plan.FrontAt(u));
            if (Inside(u, v))
                plan.Front.Add(Tile(plan, u, v));
        }

        return plan;
    }

    /// <summary>Turns a bank into sandbags, or puts sandbags where nothing is yet.</summary>
    private static void Bag(Dictionary<(int U, int V), WGTrenchCell> cells, (int U, int V) at, Func<int, int, bool> inside)
    {
        if (!inside(at.U, at.V))
            return;

        if (!cells.TryGetValue(at, out var cell) || cell is WGTrenchCell.Bank or WGTrenchCell.Wire)
            cells[at] = WGTrenchCell.Bags;
    }

    private static Vector2i Tile(WGTrenchPlan plan, int u, int v) => plan.Horizontal ? new Vector2i(u, v) : new Vector2i(v, u);

    private static WGTrenchPost Post(WGTrenchPlan plan, int u, int v, int towards)
    {
        return new WGTrenchPost(Tile(plan, u, v), plan.Horizontal ? new Vector2i(0, towards) : new Vector2i(towards, 0));
    }

    private static float Range(Random random, float min, float max) => min + (float) random.NextDouble() * (max - min);

    /// <summary>One trench line of one side.</summary>
    private sealed class Line
    {
        public int Offset;
        public int Period;
        public int Bay;
        public int Depth;
        public int Phase;
        public float Wobble;
        public float WobbleRate;
        public float WobblePhase;
        public bool Broken;
        public float BreakRate;
        public float BreakPhase;
    }
}
