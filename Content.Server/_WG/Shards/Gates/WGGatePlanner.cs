using System.Linq;
using System.Numerics;

namespace Content.Server._WG.Shards.Gates;

/// <summary>A place on the edge of a zone, as a share of that edge, so that it means the same in zones of any size.</summary>
/// <param name="Inward">The way into the zone from there.</param>
/// <param name="Share">How far along the edge, from 0 to 1.</param>
public readonly record struct WGGateSpot(Direction Inward, float Share)
{
    /// <summary>Tiles between the edge and a gate.</summary>
    private const int Off = 4;

    /// <summary>The tile so many steps in from the gate, in a zone of that size.</summary>
    public Vector2i Tile(int half, int steps = 0)
    {
        var inward = Inward.ToIntVec();
        var along = (int) MathF.Round((Share * 2 - 1) * (half - 1));
        var reach = half - Off - steps;
        return inward.X != 0 ? new Vector2i(-inward.X * reach, along) : new Vector2i(along, -inward.Y * reach);
    }

    /// <summary>The same place on the far side, where somebody who goes through comes out.</summary>
    public WGGateSpot Opposite() => this with { Inward = Inward.GetOpposite() };
}

/// <summary>Works out where the gates of a zone stand. The same numbers give the same places.</summary>
public static class WGGatePlanner
{
    /// <summary>Tiles between the arch one comes out of and any gate that leads somewhere.</summary>
    public const int Apart = 6;

    private static readonly Direction[] Sides = { Direction.North, Direction.East, Direction.South, Direction.West };

    /// <summary>The least share of an edge between two gates on it, and between a gate and a corner.</summary>
    public const float Gap = 0.2f;

    private const float Corner = 0.15f;

    /// <summary>The place on the same edge nearest to one that is clear of all that is taken, or null if there is none.</summary>
    public static WGGateSpot? Beside(WGGateSpot spot, IReadOnlyCollection<Vector2i> taken, int half)
    {
        for (var steps = 0; steps <= half; steps++)
        {
            foreach (var side in new[] { 1, -1 })
            {
                var moved = spot with { Share = spot.Share + side * steps / (2f * (half - 1)) };
                if (moved.Share is < Corner or > 1 - Corner && steps > 0)
                    continue;

                var tile = moved.Tile(half);
                if (taken.All(other => (other - tile).Length >= Apart))
                    return moved;
            }
        }

        return null;
    }

    public static List<WGGateSpot> Places(int seed, int number, int count)
    {
        // Spelled out instead of HashCode, which gives something else after every start.
        var random = new Random(unchecked(seed * 486187739 + number * 16777619 + 101));
        var sides = Sides.ToArray();
        random.Shuffle(sides);
        var places = new List<WGGateSpot>();
        for (var i = 0; i < count; i++)
        {
            // Every edge gets one before any gets a second.
            var side = sides[i % sides.Length];
            for (var tries = 0; tries < 50; tries++)
            {
                var spot = new WGGateSpot(side, Corner + random.NextSingle() * (1 - 2 * Corner));
                if (places.Exists(other => other.Inward == side && MathF.Abs(other.Share - spot.Share) < Gap))
                    continue;

                places.Add(spot);
                break;
            }
        }

        return places;
    }
}