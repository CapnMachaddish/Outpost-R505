using System.Numerics;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shapes;

/// <summary>What surrounds the land of a shape.</summary>
public enum WGLandOutside : byte
{
    Water,
    Rock,
    Wood,
    Bog,
    Mist,
    Lava,
}

/// <summary>A shape a square piece of land can have, such as an island or a valley.</summary>
[Prototype("wgLandShape")]
public sealed partial class WGLandShapePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public WGLandOutside Outside;

    /// <summary>What decides which tiles are land. A tile has to be land by all of them.</summary>
    [DataField(required: true)]
    public List<WGLandRule> Land = new();
}

/// <summary>
/// One rule of a shape. It is asked for every tile, from -1 to 1 across the square, and says how far inside the land that
/// tile is; below 0 is outside. The planner mirrors and turns the square and roughens the edge, so a rule only has to
/// describe one clean case.
/// </summary>
[ImplicitDataDefinitionForInheritors, MeansImplicitUse]
public abstract partial class WGLandRule
{
    /// <param name="x">From -1 to 1.</param>
    /// <param name="y">From -1 to 1.</param>
    /// <param name="broad">Noise of a few wide patches, from -1 to 1.</param>
    /// <param name="fine">Noise of many small patches, from -1 to 1.</param>
    public abstract float Inside(float x, float y, float broad, float fine);
}

/// <summary>Land is one or more round pieces.</summary>
public sealed partial class WGLandIsles : WGLandRule
{
    /// <summary>Middle and radius of each: x, y, r.</summary>
    [DataField(required: true)]
    public List<Vector3> Isles = new();

    public override float Inside(float x, float y, float broad, float fine)
    {
        var inside = float.MinValue;
        foreach (var isle in Isles)
        {
            inside = MathF.Max(inside, isle.Z - MathF.Sqrt((x - isle.X) * (x - isle.X) + (y - isle.Y) * (y - isle.Y)));
        }

        return inside;
    }
}

/// <summary>Land is everything but one or more round pieces.</summary>
public sealed partial class WGLandHoles : WGLandRule
{
    /// <summary>Middle and radius of each: x, y, r.</summary>
    [DataField(required: true)]
    public List<Vector3> Holes = new();

    public override float Inside(float x, float y, float broad, float fine)
    {
        var inside = float.MaxValue;
        foreach (var hole in Holes)
        {
            inside = MathF.Min(inside, MathF.Sqrt((x - hole.X) * (x - hole.X) + (y - hole.Y) * (y - hole.Y)) - hole.Z);
        }

        return inside;
    }
}

/// <summary>Land is a ring.</summary>
public sealed partial class WGLandRing : WGLandRule
{
    /// <summary>From the middle to the middle of the ring.</summary>
    [DataField]
    public float Radius = 0.74f;

    /// <summary>Half the width of the ring.</summary>
    [DataField]
    public float Half = 0.24f;

    public override float Inside(float x, float y, float broad, float fine)
    {
        return Half - MathF.Abs(MathF.Sqrt(x * x + y * y) - Radius);
    }
}

/// <summary>Land ends at a line that runs across the square.</summary>
public sealed partial class WGLandShore : WGLandRule
{
    [DataField]
    public float Line = 0.36f;

    /// <summary>How far the line swings to either side, and how often.</summary>
    [DataField]
    public float Swing;

    [DataField]
    public float Bends = 3f;

    public override float Inside(float x, float y, float broad, float fine)
    {
        return Line - y - Swing * MathF.Sin(x * Bends);
    }
}

/// <summary>Bands that wind across the square, some of them turned. Land is what lies in them, or what doesn't.</summary>
public sealed partial class WGLandBands : WGLandRule
{
    [DataField(required: true)]
    public List<WGLandBand> Bands = new();

    /// <summary>Whether the bands are what is left out, as a river is.</summary>
    [DataField]
    public bool Cut;

    public override float Inside(float x, float y, float broad, float fine)
    {
        var inside = float.MinValue;
        foreach (var band in Bands)
        {
            var (along, across) = band.Turned ? (y, x) : (x, y);
            inside = MathF.Max(inside, band.Half - MathF.Abs(across - band.At - band.Swing * MathF.Sin(along * band.Bends + band.Phase)));
        }

        return Cut ? -inside : inside;
    }
}

/// <summary>A band that winds from one side of the square to the other.</summary>
[DataDefinition]
public sealed partial class WGLandBand
{
    /// <summary>Half its width.</summary>
    [DataField(required: true)]
    public float Half;

    /// <summary>How far from the middle it runs.</summary>
    [DataField]
    public float At;

    /// <summary>How far it swings to either side, how often, and where in the swing it starts.</summary>
    [DataField]
    public float Swing;

    [DataField]
    public float Bends = 3f;

    [DataField]
    public float Phase;

    /// <summary>Whether it runs from top to bottom.</summary>
    [DataField]
    public bool Turned;
}

/// <summary>Land lies in steps with a ridge between each two.</summary>
public sealed partial class WGLandSteps : WGLandRule
{
    /// <summary>Steps from the middle to an edge.</summary>
    [DataField]
    public float Steps = 1.9f;

    /// <summary>Half the width of a ridge, as a share of a step.</summary>
    [DataField]
    public float Ridge = 0.09f;

    [DataField]
    public float Swing = 0.16f;

    [DataField]
    public float Bends = 3f;

    public override float Inside(float x, float y, float broad, float fine)
    {
        var at = (y + Swing * MathF.Sin(x * Bends)) * Steps;
        return MathF.Abs(at - MathF.Floor(at) - 0.5f) - Ridge;
    }
}

/// <summary>Land lies in patches with no plan to them.</summary>
public sealed partial class WGLandPatches : WGLandRule
{
    /// <summary>How much the wide patches count, and how much the small ones.</summary>
    [DataField]
    public float Broad;

    [DataField]
    public float Fine;

    /// <summary>Above 0 for more land than not.</summary>
    [DataField]
    public float More;

    public override float Inside(float x, float y, float broad, float fine)
    {
        return broad * Broad + fine * Fine + More;
    }
}
