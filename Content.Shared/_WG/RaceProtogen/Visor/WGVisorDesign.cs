using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>How far a number of a visor can go, and where it starts.</summary>
public readonly record struct WGVisorRange(int Min, int Max, int Default)
{
    public int Clamp(int value) => Math.Clamp(value, Min, Max);
}

/// <summary>What the screen does while nothing happens.</summary>
public enum WGVisorIdle : byte
{
    None,

    /// <summary>The face grows dimmer and brighter.</summary>
    Breathe,

    /// <summary>The face moves up and down.</summary>
    Bob,

    /// <summary>The face moves from side to side.</summary>
    Sway,

    /// <summary>A bright line runs down the screen.</summary>
    Scan,
}

/// <summary>
/// A visor as its player made it: the shape, the screen and the faces. The numbers count half pixels, tenths or percent, and
/// stay within the ranges here. <see cref="WGVisorCode"/> writes and reads it.
/// </summary>
public sealed class WGVisorDesign
{
    public const string DefaultOutline = WGVisorOutlinePrototype.Prefix + "Classic";

    public static readonly WGVisorRange WidthRange = new(60, 130, 100);
    public static readonly WGVisorRange HeightRange = new(50, 130, 100);
    public static readonly WGVisorRange SideRange = new(-3, 3, 0);
    public static readonly WGVisorRange DropRange = new(-4, 4, 0);
    public static readonly WGVisorRange TiltRange = new(-10, 10, 0);
    public static readonly WGVisorRange CurveRange = new(-10, 10, 0);
    public static readonly WGVisorRange WrapRange = new(50, 130, 100);
    public static readonly WGVisorRange RimRange = new(0, 2, 1);
    public static readonly WGVisorRange ShineRange = new(0, 10, 4);
    public static readonly WGVisorRange ScanlineRange = new(0, 10, 2);
    public static readonly WGVisorRange PixelRange = new(1, 3, 1);
    public static readonly WGVisorRange IdleRange = new(0, (int) WGVisorIdle.Scan, 0);

    /// <summary>The ID of a <see cref="WGVisorOutlinePrototype"/>.</summary>
    public string Outline = DefaultOutline;

    public int Width = WidthRange.Default;
    public int Height = HeightRange.Default;
    public int Side = SideRange.Default;
    public int Drop = DropRange.Default;
    public int Tilt = TiltRange.Default;
    public int Curve = CurveRange.Default;

    /// <summary>How far back along the head it goes.</summary>
    public int Wrap = WrapRange.Default;

    public Color Screen = Color.FromHex("#23272d");
    public Color Face = Color.FromHex("#7fe0ff");
    public Color RimColor = Color.FromHex("#5c646e");
    public int Rim = RimRange.Default;

    /// <summary>Whether a face without a color of its own takes the mood's instead of <see cref="Face"/>.</summary>
    public bool MoodColors = true;

    public int Shine = ShineRange.Default;
    public int Scanlines = ScanlineRange.Default;

    /// <summary>How large a pixel of the face is.</summary>
    public int Pixel = PixelRange.Default;

    public bool Blink = true;
    public WGVisorIdle Idle;

    /// <summary>Whether the whole screen glows in the dark, not only the face.</summary>
    public bool Glow;

    /// <summary>The faces the player changed, by the ID of their mood.</summary>
    public readonly Dictionary<string, WGVisorFace> Faces = new();

    /// <summary>The face of a mood: the player's, else that of the mood it is like, else the one the game brings.</summary>
    public WGVisorFace FaceOf(WGVisorMoodPrototype mood, IPrototypeManager prototypes)
    {
        foreach (var other in Chain(mood, prototypes))
        {
            if (Faces.TryGetValue(other.ID, out var own))
                return own;
        }

        return DefaultFace(mood, prototypes);
    }

    /// <summary>The face the game brings for a mood.</summary>
    public static WGVisorFace DefaultFace(WGVisorMoodPrototype mood, IPrototypeManager prototypes)
    {
        return Chain(mood, prototypes).Select(other => other.Face).FirstOrDefault(face => face != null) ?? new WGVisorFace();
    }

    private static IEnumerable<WGVisorMoodPrototype> Chain(WGVisorMoodPrototype mood, IPrototypeManager prototypes)
    {
        yield return mood;
        if (mood.Like is { } like && prototypes.TryIndex(like, out var other))
            yield return other;
    }
}

/// <summary>What a visor shows in one mood: eyes, mouth and two extras.</summary>
[DataDefinition]
public sealed partial class WGVisorFace
{
    /// <summary>The eyes, the mouth and the extras, in this order.</summary>
    public const int PartCount = 4;

    /// <summary>The part that closes for a blink.</summary>
    public const int Eyes = 0;

    [DataField]
    public List<WGVisorPart> Parts = new();

    /// <summary>The color of the screen in this mood, or null for the design's.</summary>
    [DataField]
    public Color? Screen;

    /// <summary>A part, or an empty one where the list is short.</summary>
    public WGVisorPart Part(int index)
    {
        return index < Parts.Count ? Parts[index] : new WGVisorPart();
    }

    /// <summary>A copy that can be changed without changing this one, with every part in it.</summary>
    public WGVisorFace Copy()
    {
        return new WGVisorFace
        {
            Screen = Screen,
            Parts = Enumerable.Range(0, PartCount).Select(i => Part(i).Copy()).ToList(),
        };
    }
}

/// <summary>One glyph of a face, or a pair of them.</summary>
[DataDefinition]
public sealed partial class WGVisorPart
{
    public static readonly WGVisorRange SizeRange = new(5, 30, 10);
    public static readonly WGVisorRange SpacingRange = new(0, 10, 4);
    public static readonly WGVisorRange SideRange = new(-10, 10, 0);
    public static readonly WGVisorRange DropRange = new(-10, 10, 0);
    public static readonly WGVisorRange TurnRange = new(-9, 9, 0);

    /// <summary>The ID of a <see cref="WGVisorGlyphPrototype"/>, or empty for nothing.</summary>
    [DataField]
    public string Shape = string.Empty;

    /// <summary>The glyph of the second of a pair that isn't even. Empty for the same one.</summary>
    [DataField]
    public string Other = string.Empty;

    /// <summary>Whether it is drawn twice, beside each other.</summary>
    [DataField]
    public bool Pair;

    /// <summary>Whether the second of a pair mirrors the first.</summary>
    [DataField]
    public bool Even = true;

    /// <summary>In tenths.</summary>
    [DataField]
    public int Size = SizeRange.Default;

    /// <summary>How far each of a pair is from the middle.</summary>
    [DataField]
    public int Spacing = SpacingRange.Default;

    [DataField]
    public int Side;

    [DataField]
    public int Drop;

    /// <summary>In tens of degrees. The second of a pair turns the other way.</summary>
    [DataField]
    public int Turn;

    /// <summary>Its color, or null for that of the face.</summary>
    [DataField]
    public Color? Color;

    [DataField]
    public bool Glow = true;

    public WGVisorPart Copy()
    {
        return (WGVisorPart) MemberwiseClone();
    }
}
