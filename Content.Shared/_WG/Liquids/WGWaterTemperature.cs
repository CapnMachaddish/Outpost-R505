namespace Content.Shared._WG.Liquids;

/// <summary>How open water's temperature falls with depth, shared by swimmers, divers, floods and pumps.</summary>
public static class WGWaterTemperature
{
    /// <summary>Depth in metres at which the sea reaches its deep temperature: a trench.</summary>
    public const float DeepDepth = 8f;

    /// <summary>Coldest open liquid water, 1 C: colder and it is ice.</summary>
    public const float Coldest = 274.15f;

    /// <summary>Warmest open water a world's climate can give, 35 C.</summary>
    public const float Warmest = 308.15f;

    /// <summary>The bottom of a deep sea unless its world says otherwise, 4 C, where water is densest.</summary>
    public const float Deep = 277.15f;

    /// <summary>Water for a world without a climate, as before temperatures followed the world: 25 C.</summary>
    public const float Default = 298.15f;

    /// <summary>Kelvin at a depth: straight down from the surface to the deep temperature at <see cref="DeepDepth"/>, never warmer below than above.</summary>
    public static float AtDepth(float surface, float deep, float depth)
    {
        deep = MathF.Min(deep, surface);
        return surface + (deep - surface) * Math.Clamp(depth / DeepDepth, 0f, 1f);
    }

    /// <summary>Open water that follows a world's seasonal air, kept liquid and short of hot.</summary>
    public static float FromAir(float air) => Math.Clamp(air, Coldest, Warmest);
}
