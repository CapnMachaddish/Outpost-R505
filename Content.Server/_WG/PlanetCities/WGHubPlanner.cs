using System.Linq;
using System.Numerics;

namespace Content.Server._WG.PlanetCities;

/// <summary>
/// Works out a hub from two numbers. The season's gives the middle, which people learn: a ragged clearing, the shop plots
/// around it and the ways out. The other gives everything beyond, new at each restart. Streets repeat the outline of the
/// clearing further and further out, and buildings fill what they leave. Needs no server and no map.
/// </summary>
public static class WGHubPlanner
{
    /// <summary>Tiles of wild ground at the very edge.</summary>
    public const int Rim = 8;

    /// <summary>The hub the counts in <see cref="WGHubFormPrototype"/> are meant for, as tiles from the middle to the edge.</summary>
    private const float UsualHalf = 108;

    /// <summary>Clearings tried before one is taken that has no room for all the shop plots.</summary>
    private const int Tries = 20;

    private const float Circle = MathF.PI * 2;

    private static readonly Vector2i[] Steps = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    #region Centre

    public static WGHubCentre PlanCentre(int season, int half, WGHubCentreSettings? settings = null)
    {
        settings ??= new WGHubCentreSettings();
        var random = new Random(season);
        WGHubCentre centre;
        var tries = 0;
        do
        {
            centre = new WGHubCentre(half, settings);
            var corners = Corners(random, settings);
            Measure(centre, random, corners);
            PickWays(centre, random, corners);
            PlacePlots(centre, random);
        }
        while (++tries < Tries && centre.Plots.Count < settings.Plots);

        return centre;
    }

    /// <summary>The ragged outline: corners near and far by turns.</summary>
    private static Vector2[] Corners(Random random, WGHubCentreSettings settings)
    {
        var corners = new Vector2[random.Next(9, 13)];
        var turn = random.NextSingle() * Circle;
        for (var i = 0; i < corners.Length; i++)
        {
            var angle = turn + (i + (random.NextSingle() - 0.5f) * 0.55f) / corners.Length * Circle;
            var (least, most) = i % 2 == 1 ? settings.Inner : settings.Outer;
            corners[i] = Direction(angle) * (least + random.NextSingle() * (most - least));
        }

        return corners;
    }

    private static void Measure(WGHubCentre centre, Random random, Vector2[] corners)
    {
        var shift = new[] { random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle() };
        for (var y = -centre.Half; y < centre.Half; y++)
        for (var x = -centre.Half; x < centre.Half; x++)
        {
            var at = new Vector2(x + 0.5f, y + 0.5f);
            var distance = float.MaxValue;
            var inside = false;
            for (int i = 0, j = corners.Length - 1; i < corners.Length; j = i++)
            {
                var (a, b) = (corners[j], corners[i]);
                var side = b - a;
                var along = Math.Clamp(Vector2.Dot(at - a, side) / side.LengthSquared(), 0, 1);
                distance = MathF.Min(distance, (at - a - side * along).Length());
                if (a.Y > at.Y != b.Y > at.Y && at.X < side.X * (at.Y - a.Y) / side.Y + a.X)
                    inside = !inside;
            }

            // Roughens the edge of the clearing and fades out beyond it, so streets further out run smoothly.
            var rough = 1.6f * MathF.Sin(at.X * 0.55f + shift[0] * Circle) * MathF.Sin(at.Y * 0.5f + shift[1] * Circle)
                        + MathF.Sin(at.X * 1.15f + shift[2] * Circle) * MathF.Sin(at.Y * 1.25f + shift[3] * Circle);
            var edge = inside ? rough - distance : distance + rough * MathF.Max(0, 1 - distance / 9);

            // The space for respect is part of the clearing to the last tile, however small the outline came out.
            centre[x, y] = MathF.Min(edge, at.Length() - centre.Settings.Respect - 1);
        }
    }

    /// <summary>Ways out leave from corners of the clearing, as far from one another as there are corners for.</summary>
    private static void PickWays(WGHubCentre centre, Random random, Vector2[] corners)
    {
        var angles = corners.Select(corner => MathF.Atan2(corner.Y, corner.X)).ToArray();
        var wanted = Math.Min(centre.Settings.Ways, angles.Length);
        for (var apart = 1.15f; centre.Ways.Count < wanted && apart > -0.1f; apart -= 0.1f)
        {
            random.Shuffle(angles);
            foreach (var angle in angles)
            {
                if (centre.Ways.Count < wanted && !centre.Ways.Contains(angle) && centre.Ways.All(way => Between(way, angle) > apart))
                    centre.Ways.Add(angle);
            }
        }
    }

    /// <summary>
    /// Puts shop plots as near to the road around the clearing as their corners allow, one after another round the circle.
    /// Each further pass takes places a bit further out.
    /// </summary>
    private static void PlacePlots(WGHubCentre centre, Random random)
    {
        var settings = centre.Settings;
        var side = settings.PlotSide;
        var start = random.NextSingle() * Circle;
        for (var pass = 0; pass < 14; pass++)
        for (var k = 0; k < settings.Plots * 3; k++)
        {
            if (centre.Plots.Count == settings.Plots)
                return;

            var towards = Direction(start + (k * (pass < 2 ? 3 : 1) + pass * 0.37f) / (settings.Plots * 3) * Circle);
            for (var reach = settings.Inner.Least; reach < centre.Half - Rim - side; reach++)
            {
                var corner = new Vector2i((int) MathF.Round(towards.X * reach - side / 2f), (int) MathF.Round(towards.Y * reach - side / 2f));
                var plot = new Box2i(corner, corner + new Vector2i(side, side));
                var near = Nearest(centre, plot);
                if (near < settings.Road + 0.5f)
                    continue;

                if (near < settings.Road + (pass < 4 ? 6 : pass < 8 ? 14 : 26)
                    && !InTheWay(centre, plot)
                    && centre.Plots.All(other => !Overlaps(other, plot, 2)))
                {
                    centre.Plots.Add(plot);
                    break;
                }

                if (pass < 4)
                    break;
            }
        }
    }

    private static float Nearest(WGHubCentre centre, Box2i area)
    {
        var near = float.MaxValue;
        for (var y = area.Bottom; y < area.Top; y++)
        for (var x = area.Left; x < area.Right; x++)
        {
            near = MathF.Min(near, centre[x, y]);
        }

        return near;
    }

    /// <summary>Whether something would stand in one of the ways out, which run straight as far as the plots reach.</summary>
    private static bool InTheWay(WGHubCentre centre, Box2i area)
    {
        const float room = 3.5f;
        foreach (var way in centre.Ways)
        {
            for (var r = centre.Settings.Inner.Least - 2; r < centre.Half; r += 2)
            {
                var at = Direction(way) * r;
                if (at.X > area.Left - room && at.X < area.Right + room && at.Y > area.Bottom - room && at.Y < area.Top + room)
                    return true;
            }
        }

        return false;
    }

    #endregion

    #region Everything beyond

    public static WGHubPlan Plan(WGHubCentre centre, WGHubFormPrototype form, WGHubFolk folk, int seed)
    {
        var random = new Random(seed);
        if (form.Deserted)
            folk = WGHubFolk.PlayersOnly;

        var plan = new WGHubPlan(centre);
        LayStreets(plan, form);
        foreach (var plot in centre.Plots)
        {
            Take(plan, plot);
        }

        if (form.River)
            LayRiver(plan, random);
        LayWays(plan, form, random);
        LayLanes(plan);

        // Building ground nearest to the clearing goes first, with a little disorder.
        var spots = new List<(Vector2i Tile, float Order)>();
        for (var y = Rim - plan.Half; y < plan.Half - Rim; y += 2)
        for (var x = Rim - plan.Half; x < plan.Half - Rim; x += 2)
        {
            if (plan[x, y] == WGHubTile.Open)
                spots.Add((new Vector2i(x, y), MathF.Max(0, centre[x, y]) + random.NextSingle() * 7));
        }

        var shops = folk switch { WGHubFolk.Residents => 0.17f, WGHubFolk.Few => 0.05f, _ => 0f };
        if (form.Lots.Count > 0)
            PlaceLots(plan, form, folk, random, spots, shops);
        if (form.Things.Count > 0)
            PlaceThings(plan, form, random, spots, shops);

        return plan;
    }

    private static void LayStreets(WGHubPlan plan, WGHubFormPrototype form)
    {
        var road = plan.Centre.Settings.Road;
        for (var y = -plan.Half; y < plan.Half; y++)
        for (var x = -plan.Half; x < plan.Half; x++)
        {
            var distance = plan.Centre[x, y];
            var rim = x < Rim - plan.Half || y < Rim - plan.Half || x >= plan.Half - Rim || y >= plan.Half - Rim;
            var street = distance < road || form.Block is { } block && (distance - road) % (block + form.Street) >= block;
            plan[x, y] = rim ? WGHubTile.Rim : distance <= 0 ? WGHubTile.Wild : street ? WGHubTile.Street : WGHubTile.Open;
        }
    }

    /// <summary>A river to one side of the middle, from edge to edge. It goes around what stands there already.</summary>
    private static void LayRiver(WGHubPlan plan, Random random)
    {
        const float half = 5;
        var at = plan.Half * (random.Next(2) == 0 ? -0.66f : 0.66f);
        var swing = plan.Half * 0.06f;
        var start = random.NextSingle() * Circle;
        for (var x = -plan.Half; x < plan.Half; x++)
        {
            var middle = at + swing * MathF.Sin(x * 3.5f / plan.Half + start);
            for (var y = -plan.Half; y < plan.Half; y++)
            {
                if (plan[x, y] is WGHubTile.Open or WGHubTile.Street && MathF.Abs(y + 0.5f - middle) < half)
                    plan[x, y] = WGHubTile.Water;
            }
        }
    }

    /// <summary>The ways out run straight past the shop plots and bend after that. They bridge water.</summary>
    private static void LayWays(WGHubPlan plan, WGHubFormPrototype form, Random random)
    {
        foreach (var way in plan.Centre.Ways)
        {
            var bend = (random.NextSingle() - 0.5f) * form.WayBend;
            for (var r = plan.Centre.Settings.Inner.Least - 4; r < plan.Half * 2; r += 0.7f)
            {
                var at = Direction(way + bend * MathF.Max(0, r - 58) / plan.Half) * r;
                if (MathF.Abs(at.X) >= plan.Half || MathF.Abs(at.Y) >= plan.Half)
                    break;

                for (var y = (int) MathF.Floor(at.Y - form.WayHalf); y <= at.Y + form.WayHalf; y++)
                for (var x = (int) MathF.Floor(at.X - form.WayHalf); x <= at.X + form.WayHalf; x++)
                {
                    if (plan.Contains(x, y)
                        && plan[x, y] is WGHubTile.Open or WGHubTile.Rim or WGHubTile.Water
                        && (new Vector2(x + 0.5f, y + 0.5f) - at).Length() <= form.WayHalf + 0.3f)
                    {
                        plan[x, y] = WGHubTile.Street;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Keeps a way open from every shop plot to the road around the clearing before anything else is built. Most stand at
    /// that road already. One further out gets a lane, which bridges water.
    /// </summary>
    private static void LayLanes(WGHubPlan plan)
    {
        foreach (var plot in plan.Centre.Plots)
        {
            var from = new Dictionary<Vector2i, Vector2i>();
            var open = new Queue<Vector2i>();
            foreach (var tile in Around(plot))
            {
                if (plan.Contains(tile.X, tile.Y) && plan[tile.X, tile.Y] != WGHubTile.Taken && from.TryAdd(tile, tile))
                    open.Enqueue(tile);
            }

            while (open.TryDequeue(out var tile))
            {
                if (plan.Centre[tile.X, tile.Y] < plan.Centre.Settings.Road)
                {
                    PaveBack(plan, from, tile);
                    break;
                }

                foreach (var step in Steps)
                {
                    var next = tile + step;
                    if (plan.Contains(next.X, next.Y) && plan[next.X, next.Y] != WGHubTile.Taken && from.TryAdd(next, tile))
                        open.Enqueue(next);
                }
            }
        }
    }

    /// <summary>Makes street of the way that led to a tile, three tiles wide where there is room.</summary>
    private static void PaveBack(WGHubPlan plan, Dictionary<Vector2i, Vector2i> from, Vector2i tile)
    {
        while (true)
        {
            for (var y = tile.Y - 1; y <= tile.Y + 1; y++)
            for (var x = tile.X - 1; x <= tile.X + 1; x++)
            {
                if (plan.Contains(x, y) && plan[x, y] is WGHubTile.Open or WGHubTile.Water)
                    plan[x, y] = WGHubTile.Street;
            }

            if (from[tile] == tile)
                return;

            tile = from[tile];
        }
    }

    private static void PlaceLots(WGHubPlan plan, WGHubFormPrototype form, WGHubFolk folk, Random random, List<(Vector2i Tile, float Order)> spots, float shops)
    {
        var areas = new List<Box2i>();
        spots.Sort((a, b) => a.Order.CompareTo(b.Order));
        for (var pass = 0; pass < (form.Loose ? 1 : 2); pass++)
        foreach (var (tile, _) in spots)
        {
            if (plan[tile.X, tile.Y] != WGHubTile.Open)
                continue;

            for (var i = random.Next(Math.Min(3, form.Lots.Count)); i < form.Lots.Count; i++)
            {
                if (i == form.Lots.Count - 1 && random.NextSingle() < form.Yards)
                    break;

                var area = new Box2i(tile, tile + form.Lots[i]);
                if (!IsFree(plan, area, 0))
                    continue;

                Take(plan, area);
                areas.Add(area);
                break;
            }
        }

        var reached = Walk(plan);
        areas.RemoveAll(area => DropSealed(plan, reached, area));
        areas = areas.OrderBy(area => area.Center.LengthSquared()).ToList();

        // Landmarks are the largest there are, whichever of those that are equal.
        var uses = new WGHubLotUse?[areas.Count];
        var any = Enumerable.Range(0, areas.Count).ToArray();
        random.Shuffle(any);
        foreach (var i in any.OrderByDescending(i => areas[i].Area).Take(form.Landmarks))
        {
            uses[i] = WGHubLotUse.Landmark;
        }

        var wanted = (int) MathF.Round(areas.Count * shops);
        for (var i = 0; i < areas.Count; i++)
        {
            if (uses[i] != null)
                continue;

            if (random.NextSingle() < form.Gardens)
            {
                uses[i] = WGHubLotUse.Garden;
            }
            else if (wanted > 0 && random.NextSingle() < 0.7f)
            {
                uses[i] = WGHubLotUse.Shop;
                wanted--;
            }
        }

        for (var i = 0; i < areas.Count; i++)
        {
            var use = uses[i] ?? Pick(random, form.Uses, entry => entry.Value).Key;
            if (folk == WGHubFolk.PlayersOnly && use is WGHubLotUse.Home or WGHubLotUse.Shop)
                use = WGHubLotUse.Shut;
            plan.Lots.Add(new WGHubLot(areas[i], use));
        }
    }

    private static void PlaceThings(WGHubPlan plan, WGHubFormPrototype form, Random random, List<(Vector2i Tile, float Order)> spots, float shops)
    {
        var wanted = (int) MathF.Round(form.ThingCount * MathF.Pow(plan.Half / UsualHalf, 2));
        var order = spots.Select(spot => spot.Tile).ToArray();
        random.Shuffle(order);
        foreach (var tile in order)
        {
            if (plan.Things.Count == wanted)
                break;

            if ((plan.Centre[tile.X, tile.Y] + form.ThingRing / 2f) % form.ThingRing > form.ThingSpread)
                continue;

            var thing = Pick(random, form.Things, entry => entry.Weight);
            var size = new Vector2i(random.Next(thing.Long.X, thing.Long.Y + 1), random.Next(thing.Short.X, thing.Short.Y + 1));
            var least = new Vector2i(thing.Long.X, thing.Short.X);
            var upright = random.Next(2) == 0;
            if ((Fit(plan, form, tile, size, ref upright) ?? Fit(plan, form, tile, least, ref upright)) is not { } area)
                continue;

            Take(plan, area);
            plan.Things.Add(new WGHubPlacedThing(area, thing.Kind, upright, thing.Shop && random.NextSingle() < shops * 1.6f));
        }

        var reached = Walk(plan);
        plan.Things.RemoveAll(thing => DropSealed(plan, reached, thing.Area));
    }

    /// <summary>The place of a thing around a tile, turned if it only fits the other way, or null if it doesn't fit.</summary>
    private static Box2i? Fit(WGHubPlan plan, WGHubFormPrototype form, Vector2i tile, Vector2i size, ref bool upright)
    {
        foreach (var way in new[] { upright, !upright })
        {
            var turned = way ? new Vector2i(size.Y, size.X) : size;
            var corner = tile - turned / 2;
            var area = new Box2i(corner, corner + turned);
            if (!IsFree(plan, area, form.ThingGap))
                continue;

            upright = way;
            return area;
        }

        return null;
    }

    #endregion

    /// <summary>Whether an area and so many tiles around it are open ground inside the rim.</summary>
    private static bool IsFree(WGHubPlan plan, Box2i area, int gap)
    {
        if (area.Left - gap < Rim - plan.Half || area.Bottom - gap < Rim - plan.Half || area.Right + gap > plan.Half - Rim || area.Top + gap > plan.Half - Rim)
            return false;

        for (var y = area.Bottom - gap; y < area.Top + gap; y++)
        for (var x = area.Left - gap; x < area.Right + gap; x++)
        {
            if (plan[x, y] != WGHubTile.Open)
                return false;
        }

        return true;
    }

    private static void Take(WGHubPlan plan, Box2i area, WGHubTile tile = WGHubTile.Taken)
    {
        for (var y = area.Bottom; y < area.Top; y++)
        for (var x = area.Left; x < area.Right; x++)
        {
            plan[x, y] = tile;
        }
    }

    /// <summary>Every tile that can be reached on foot from the middle.</summary>
    public static HashSet<Vector2i> Walk(WGHubPlan plan)
    {
        var reached = new HashSet<Vector2i> { Vector2i.Zero };
        var open = new Stack<Vector2i>();
        open.Push(Vector2i.Zero);
        while (open.TryPop(out var tile))
        {
            foreach (var step in Steps)
            {
                var next = tile + step;
                if (plan.Contains(next.X, next.Y) && plan[next.X, next.Y] is not (WGHubTile.Taken or WGHubTile.Water) && reached.Add(next))
                    open.Push(next);
            }
        }

        return reached;
    }

    /// <summary>The tiles along the four sides of an area.</summary>
    public static IEnumerable<Vector2i> Around(Box2i area)
    {
        for (var x = area.Left; x < area.Right; x++)
        {
            yield return new Vector2i(x, area.Bottom - 1);
            yield return new Vector2i(x, area.Top);
        }

        for (var y = area.Bottom; y < area.Top; y++)
        {
            yield return new Vector2i(area.Left - 1, y);
            yield return new Vector2i(area.Right, y);
        }
    }

    /// <summary>Turns a building nobody could walk up to into a yard. False if it can be reached.</summary>
    private static bool DropSealed(WGHubPlan plan, HashSet<Vector2i> reached, Box2i area)
    {
        if (Around(area).Any(reached.Contains))
            return false;

        Take(plan, area, WGHubTile.Open);
        return true;
    }

    /// <summary>Whether two areas have less than so many tiles between them.</summary>
    public static bool Overlaps(Box2i a, Box2i b, int gap = 0)
    {
        return a.Left < b.Right + gap && b.Left < a.Right + gap && a.Bottom < b.Top + gap && b.Bottom < a.Top + gap;
    }

    private static T Pick<T>(Random random, IReadOnlyCollection<T> from, Func<T, float> weight)
    {
        var left = random.NextSingle() * from.Sum(weight);
        foreach (var one in from)
        {
            left -= weight(one);
            if (left <= 0)
                return one;
        }

        return from.Last();
    }

    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private static float Between(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, Circle));
}
