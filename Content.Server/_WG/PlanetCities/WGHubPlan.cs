namespace Content.Server._WG.PlanetCities;

/// <summary>What a tile of a planned hub is.</summary>
public enum WGHubTile : byte
{
    /// <summary>Open ground, a yard or a field.</summary>
    Open,
    Street,

    /// <summary>The clearing in the middle.</summary>
    Wild,

    /// <summary>Wild ground at the very edge.</summary>
    Rim,
    Water,

    /// <summary>Under a building, a shop plot or something else that stands there.</summary>
    Taken,
}

/// <summary>What the middle of a hub is like. Every measure is in tiles.</summary>
public sealed record WGHubCentreSettings
{
    /// <summary>How far around what stands in the middle nothing may be built.</summary>
    public int Respect { get; init; } = 7;

    /// <summary>The least and the most from the middle to the inner corners of the clearing, and to its outer ones.</summary>
    public (float Least, float Most) Inner { get; init; } = (16, 21);

    public (float Least, float Most) Outer { get; init; } = (25, 34);

    /// <summary>Width of the road that follows the clearing.</summary>
    public int Road { get; init; } = 5;

    /// <summary>How many plots for players' shops stand along that road, and how long their sides are.</summary>
    public int Plots { get; init; } = 10;

    public int PlotSide { get; init; } = 12;

    /// <summary>How many ways lead out.</summary>
    public int Ways { get; init; } = 5;
}

/// <summary>
/// The middle of a hub: a ragged clearing, the road around it, the shop plots along that road and the ways out. It comes
/// from the season's number alone. Tiles are counted from the middle, from -Half to Half - 1.
/// </summary>
public sealed class WGHubCentre(int half, WGHubCentreSettings settings)
{
    private readonly float[] _distance = new float[half * 2 * half * 2];

    public readonly int Half = half;
    public readonly WGHubCentreSettings Settings = settings;
    public readonly List<Box2i> Plots = new();

    /// <summary>The direction of each way out, in radians.</summary>
    public readonly List<float> Ways = new();

    /// <summary>How far a tile is from the edge of the clearing. Below 0 is inside.</summary>
    public float this[int x, int y]
    {
        get => _distance[(y + Half) * Half * 2 + x + Half];
        internal set => _distance[(y + Half) * Half * 2 + x + Half] = value;
    }
}

public readonly record struct WGHubLot(Box2i Area, WGHubLotUse Use);

/// <param name="Upright">Whether its long side runs up and down.</param>
public readonly record struct WGHubPlacedThing(Box2i Area, string Kind, bool Upright, bool Shop);

/// <summary>A whole hub, ready to be built.</summary>
public sealed class WGHubPlan(WGHubCentre centre)
{
    private readonly WGHubTile[] _tiles = new WGHubTile[centre.Half * 2 * centre.Half * 2];

    public readonly WGHubCentre Centre = centre;
    public readonly List<WGHubLot> Lots = new();
    public readonly List<WGHubPlacedThing> Things = new();

    public int Half => Centre.Half;

    public WGHubTile this[int x, int y]
    {
        get => _tiles[(y + Half) * Half * 2 + x + Half];
        internal set => _tiles[(y + Half) * Half * 2 + x + Half] = value;
    }

    public bool Contains(int x, int y) => x >= -Half && y >= -Half && x < Half && y < Half;
}
