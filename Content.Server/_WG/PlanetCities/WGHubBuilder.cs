using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetCities.Plots;

namespace Content.Server._WG.PlanetCities;

/// <summary>A building of a hub: what stands where.</summary>
/// <param name="Plot">Turned already.</param>
/// <param name="Origin">The tile its corner at 0,0 is on.</param>
public sealed record WGHubBuilding(WGCityPlot Plot, Vector2i Origin, WGHubLotUse Use)
{
    public Box2i Area => new(Origin, Origin + Plot.Size);
}

/// <summary>
/// Picks buildings for the lots of a planned hub. Each stands at the edge of its lot with its front door to a street, or at
/// least to ground people can walk on. The same numbers give the same buildings.
/// </summary>
public static class WGHubBuilder
{
    /// <summary>How much likelier a door is to open on a street than on a yard.</summary>
    private const float StreetFirst = 6f;

    /// <summary>The districts for each use, and how likely each is. A use that isn't here has no building.</summary>
    private static readonly Dictionary<WGHubLotUse, Dictionary<string, float>> Districts = new()
    {
        [WGHubLotUse.Landmark] = new() { ["bars"] = 3, ["clinics"] = 2, ["industrial"] = 2, ["warehouses"] = 1, ["lots"] = 1, ["civic"] = 3, ["police"] = 2 },
        [WGHubLotUse.Shop] = new() { ["shops"] = 1 },
        [WGHubLotUse.Home] = new() { ["homes"] = 6, ["bars"] = 1, ["industrial"] = 1, ["warehouses"] = 1 },
        [WGHubLotUse.Shut] = new() { ["homes"] = 4, ["shops"] = 2, ["bars"] = 1, ["industrial"] = 1, ["warehouses"] = 1 },
    };

    public static bool HasBuilding(WGHubLotUse use) => Districts.ContainsKey(use);

    public static List<WGHubBuilding> Build(WGHubPlan plan, IReadOnlyList<WGCityPlot> plots, int seed)
    {
        var random = new Random(seed);
        var walk = WGHubPlanner.Walk(plan);
        var turned = plots.SelectMany(plot => Enumerable.Range(0, 4).Select(plot.Turned)).ToList();
        var used = new Dictionary<string, int>();
        var buildings = new List<WGHubBuilding>();
        foreach (var lot in plan.Lots)
        {
            if (!Districts.TryGetValue(lot.Use, out var districts))
                continue;

            var choices = new List<(WGHubBuilding Building, float Weight)>();
            foreach (var plot in turned)
            {
                if (!districts.TryGetValue(plot.District, out var weight) || plot.Size.X > lot.Area.Width || plot.Size.Y > lot.Area.Height)
                    continue;

                var building = new WGHubBuilding(plot, Stand(lot.Area, plot), lot.Use);
                var steps = plot.FrontDoors.ConvertAll(door => building.Origin + door + plot.Front);
                if (steps.Count == 0 || !steps.Exists(walk.Contains))
                    continue;

                // One that fills its lot, and that isn't on every corner already.
                var share = (float) building.Area.Area / lot.Area.Area;
                weight *= share * share / MathF.Pow(1 + used.GetValueOrDefault(plot.Name), 2);
                if (steps.Exists(step => plan[step.X, step.Y] == WGHubTile.Street))
                    weight *= StreetFirst;
                choices.Add((building, weight));
            }

            if (choices.Count == 0)
                continue;

            var left = random.NextSingle() * choices.Sum(choice => choice.Weight);
            var chosen = choices.Find(choice => (left -= choice.Weight) <= 0).Building ?? choices[^1].Building;
            used[chosen.Plot.Name] = used.GetValueOrDefault(chosen.Plot.Name) + 1;
            buildings.Add(chosen);
        }

        return buildings;
    }

    /// <summary>At the edge its front is on, in the middle of that.</summary>
    private static Vector2i Stand(Box2i lot, WGCityPlot plot)
    {
        var spare = lot.Size - plot.Size;
        var front = plot.Front;
        return lot.BottomLeft + new Vector2i(
            front.X == 0 ? spare.X / 2 : front.X > 0 ? spare.X : 0,
            front.Y == 0 ? spare.Y / 2 : front.Y > 0 ? spare.Y : 0);
    }

    /// <summary>The tiles of a paved way from each front door straight to the street, where there is one within reach.</summary>
    public static HashSet<Vector2i> Paths(WGHubPlan plan, IReadOnlyCollection<WGHubBuilding> buildings, int reach = 8)
    {
        var built = buildings.SelectMany(one => one.Plot.Floor.Select(tile => one.Origin + tile.At)).ToHashSet();
        var paths = new HashSet<Vector2i>();
        foreach (var building in buildings)
        foreach (var door in building.Plot.FrontDoors)
        {
            var way = new List<Vector2i>();
            for (var steps = 1; steps <= reach; steps++)
            {
                var tile = building.Origin + door + building.Plot.Front * steps;
                if (!plan.Contains(tile.X, tile.Y) || built.Contains(tile) || plan[tile.X, tile.Y] == WGHubTile.Water)
                    break;

                if (plan[tile.X, tile.Y] == WGHubTile.Street)
                {
                    paths.UnionWith(way);
                    break;
                }

                way.Add(tile);
            }
        }

        return paths;
    }

    /// <summary>
    /// Where street lamps stand: at the edge of streets that are wide enough, so many tiles apart, and not before a door.
    /// </summary>
    public static List<Vector2i> Lamps(WGHubPlan plan, IEnumerable<WGHubBuilding> buildings, int apart)
    {
        var doors = buildings.SelectMany(one => one.Plot.FrontDoors.Select(door => one.Origin + door + one.Plot.Front)).ToList();
        var lamps = new List<Vector2i>();
        for (var y = -plan.Half; y < plan.Half; y++)
        for (var x = -plan.Half; x < plan.Half; x++)
        {
            var tile = new Vector2i(x, y);
            if (!IsStreet(tile) || !Steps.Any(step => !IsStreet(tile + step) && Wide(tile, -step)))
                continue;
            if (lamps.Exists(lamp => (lamp - tile).Length < apart) || doors.Exists(door => (door - tile).Length < 2.5f))
                continue;

            lamps.Add(tile);
        }

        return lamps;

        bool IsStreet(Vector2i at) => plan.Contains(at.X, at.Y) && plan[at.X, at.Y] == WGHubTile.Street;

        bool Wide(Vector2i at, Vector2i across) => IsStreet(at + across) && IsStreet(at + across * 2) && IsStreet(at + across * 3);
    }

    private static readonly Vector2i[] Steps = { new(0, 1), new(0, -1), new(1, 0), new(-1, 0) };
}
