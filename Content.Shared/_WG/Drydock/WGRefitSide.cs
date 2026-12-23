using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Drydock;

/// <summary>One side of a ship, as seen from its helm.</summary>
[Serializable, NetSerializable]
public enum WGRefitSide : byte
{
    Front,
    Back,
    Left,
    Right,
}

/// <summary>What plating one side of the berthed ship to a tier comes to.</summary>
[Serializable, NetSerializable]
public sealed class WGDrydockSideEntry
{
    public WGRefitSide Side;

    /// <summary>Walls on that side the refit would replace.</summary>
    public int Walls;

    /// <summary>Price of that side, before any price rule.</summary>
    public int Price;

    /// <summary>Bill of that side when paying with materials.</summary>
    public Dictionary<string, int> Materials = new();
}

/// <summary>
/// A drydock order to plate one side of a ship, written as a refit id so it travels the console, terminal and booking
/// paths that refits take, as <see cref="ShipModules.WGShipModuleFitting"/> does.
/// </summary>
public static class WGRefitSideOrder
{
    private const char Separator = '@';

    private static readonly WGRefitSide[] Sides = { WGRefitSide.Front, WGRefitSide.Back, WGRefitSide.Left, WGRefitSide.Right };

    /// <summary>The refit id that plates one side.</summary>
    public static string Key(string refit, WGRefitSide side)
    {
        return string.Concat(refit, "@", side.ToString());
    }

    /// <summary>Reads a side order out of a refit id; false for an ordinary refit.</summary>
    public static bool TryParse(string? key, out string refit, out WGRefitSide side)
    {
        refit = string.Empty;
        side = default;
        if (key == null)
            return false;

        var at = key.LastIndexOf(Separator);
        if (at <= 0)
            return false;

        var name = key.Substring(at + 1);
        foreach (var known in Sides)
        {
            if (known.ToString() != name)
                continue;

            refit = key.Substring(0, at);
            side = known;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The side a point on the hull belongs to. The hull is cut corner to corner, so each wall has exactly one side.
    /// </summary>
    /// <param name="point">The point, in the ship's frame.</param>
    /// <param name="bounds">The ship's bounds, in the same frame.</param>
    /// <param name="front">How far the helm is turned from the ship's north.</param>
    public static WGRefitSide SideOf(Vector2 point, Box2 bounds, Angle front)
    {
        var half = Vector2.Max(bounds.Size / 2f, new Vector2(0.5f, 0.5f));
        var offset = (-front).RotateVec((point - bounds.Center) / half);
        if (MathF.Abs(offset.Y) >= MathF.Abs(offset.X))
            return offset.Y >= 0f ? WGRefitSide.Front : WGRefitSide.Back;

        return offset.X >= 0f ? WGRefitSide.Right : WGRefitSide.Left;
    }
}
