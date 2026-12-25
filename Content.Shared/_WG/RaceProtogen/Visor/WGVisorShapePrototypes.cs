using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>A base shape of the visor. Tools/_WG/RaceProtogen/gen_visor.py writes these.</summary>
[Prototype("wgVisorOutline")]
public sealed partial class WGVisorOutlinePrototype : IPrototype
{
    /// <summary>What every ID starts with; a saved visor leaves it out.</summary>
    public const string Prefix = "WGVisorOutline";

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Order;

    /// <summary>Half widths from top to bottom, 1 being the whole width. 0 is no visor there.</summary>
    [DataField(required: true)]
    public List<float> Rows = new();

    /// <summary>Half widths of a gap in the middle, from top to bottom.</summary>
    [DataField]
    public List<float> Gap = new();
}

/// <summary>A pixel shape for an eye, a mouth or anything else on a visor. gen_visor.py writes these.</summary>
[Prototype("wgVisorGlyph")]
public sealed partial class WGVisorGlyphPrototype : IPrototype
{
    /// <summary>What every ID starts with; a saved visor leaves it out.</summary>
    public const string Prefix = "WGVisorGlyph";

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>Where the editor lists it. Any part of a face can use any glyph.</summary>
    [DataField]
    public WGVisorGlyphGroup Group;

    [DataField]
    public int Order;

    /// <summary>Its pixels, a '#' for each one that is drawn.</summary>
    [DataField(required: true)]
    public List<string> Rows = new();
}

public enum WGVisorGlyphGroup : byte
{
    Eye,
    Mouth,
    Extra,
}

/// <summary>
/// Which pixels are head, so a visor can't leave it: 16 rows of 16 pixels, from 8 pixels left of the sprite's edge. The
/// left side mirrors the right one. Lengths are in half pixels of the body, from the same corner. gen_visor.py reads the
/// pixels off the head sprite and has the rest.
/// </summary>
[Prototype("wgVisorHead")]
public sealed partial class WGVisorHeadPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Where the middle of a visor is in front.</summary>
    [DataField(required: true)]
    public Vector2 Center;

    /// <summary>Half the width and half the height of one of 100%.</summary>
    [DataField(required: true)]
    public Vector2 Half;

    /// <summary>How far apart the parts of a face are, 1 being as far as on a Protogen's visor.</summary>
    [DataField]
    public Vector2 Spread = Vector2.One;

    /// <summary>Where the middle of it is from the side, from the top.</summary>
    [DataField(required: true)]
    public float SideMiddle;

    [DataField(required: true)]
    public float SideHalf;

    /// <summary>How far one of 100% runs back along the head.</summary>
    [DataField(required: true)]
    public float SideLength;

    /// <summary>How far it can stand out from the head, 0 or 1.</summary>
    [DataField]
    public int Margin;

    [DataField(required: true)]
    public List<string> Front = new();

    [DataField(required: true)]
    public List<string> Side = new();
}
