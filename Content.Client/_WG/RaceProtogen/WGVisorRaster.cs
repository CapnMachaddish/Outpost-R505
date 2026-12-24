using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceProtogen;

/// <summary>
/// A visor in one mood as pixels: for each frame a sheet of the four facings with what is lit like the body, and one with
/// what glows.
/// </summary>
public sealed class WGVisorPicture(int size)
{
    /// <summary>The width and height of a facing.</summary>
    public readonly int Size = size;

    public readonly List<byte[]> Lit = new();
    public readonly List<byte[]> Glow = new();

    /// <summary>How long each frame shows, in seconds.</summary>
    public readonly List<float> Delays = new();
}

/// <summary>
/// Draws a <see cref="WGVisorDesign"/> in one mood on a <see cref="WGVisorScreen"/>, and nothing outside it. Everything a
/// frame shares is worked out once, and the frames are only drawn when a visor changes.
/// </summary>
public sealed class WGVisorRaster
{
    // The idle animation has eight steps. A blink cuts the end off one of them.
    private const int Steps = 8, BlinkStep = 5;
    private const float StepTime = 0.6f, BlinkTime = 0.15f, OpenTime = 4.2f;

    /// <summary>How bright the brightest pixel of a visor without a face of its own is in the color of a mood.</summary>
    private const float ArtLight = 0.8f;

    private readonly IPrototypeManager _prototypes;
    private readonly WGVisorDesign _design;
    private readonly WGVisorScreen _screen;

    private WGVisorRaster(WGVisorDesign design, WGVisorScreen screen, IPrototypeManager prototypes)
    {
        _design = design;
        _screen = screen;
        _prototypes = prototypes;
    }

    /// <summary>Draws a mood of a visor.</summary>
    /// <param name="still">One frame only, for reduced motion.</param>
    public static WGVisorPicture Draw(WGVisorDesign design, WGVisorMoodPrototype mood, WGVisorScreen screen, IPrototypeManager prototypes, bool still)
    {
        return new WGVisorRaster(design, screen, prototypes).Draw(mood, still);
    }

    /// <summary>The screen of a design without a face, as one sheet.</summary>
    public static byte[] DrawBlank(WGVisorDesign design, WGVisorScreen screen, IPrototypeManager prototypes)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(screen.Size)];
        foreach (var spot in new WGVisorRaster(design, screen, prototypes).Spots(design.Screen))
        {
            Put(sheet, spot.Index, spot.Color);
        }

        return sheet;
    }

    /// <summary>
    /// The visor of a custom body whose player made no face for it: its art in the color of the mood, as a visor marking has
    /// it. Null when the mood changes nothing.
    /// </summary>
    /// <param name="always">Whether it is drawn all the same.</param>
    public static WGVisorPicture? DrawArt(WGVisorCut cut, WGVisorMoodPrototype mood, bool always = false)
    {
        if (!always && mood.Color == null && mood.Dim >= 1f)
            return null;

        var brightest = 1f;
        for (var i = 0; i < cut.Art.Length; i += 4)
        {
            brightest = MathF.Max(brightest, Light(cut.Art, i));
        }

        var picture = new WGVisorPicture(cut.Screen.Size);
        var sheet = new byte[BodyRigRules.SheetBytes(picture.Size)];
        foreach (var side in cut.Screen.Sides)
        {
            foreach (var point in side.Points)
            {
                var from = BodyRigRules.PixelIndex(cut.Span, side.Facing, point.X / cut.Detail, point.Y / cut.Detail);
                var color = mood.Color is { } own
                    ? Dimmed(own, 0.4f + (ArtLight - 0.4f) * Light(cut.Art, from) / brightest)
                    : Dimmed(new Color(cut.Art[from], cut.Art[from + 1], cut.Art[from + 2]), mood.Dim);
                Put(sheet, BodyRigRules.PixelIndex(picture.Size, side.Facing, point.X, point.Y), color);
            }
        }

        picture.Lit.Add(sheet);
        picture.Glow.Add(new byte[sheet.Length]);
        picture.Delays.Add(1f);
        return picture;
    }

    private static float Light(byte[] sheet, int index)
    {
        return Math.Max(sheet[index], Math.Max(sheet[index + 1], sheet[index + 2]));
    }

    private static void Put(byte[] sheet, int index, Color color)
    {
        sheet[index] = color.RByte;
        sheet[index + 1] = color.GByte;
        sheet[index + 2] = color.BByte;
        sheet[index + 3] = byte.MaxValue;
    }

    /// <summary>A pixel of the screen, with its color before any face is on it.</summary>
    private readonly record struct Spot(int Index, WGVisorSide Side, WGVisorPoint Point, Color Color, bool Rim);

    /// <summary>A moment of the animation. A phase of -1 is a visor at rest.</summary>
    private readonly record struct Moment(float Time, float Phase, bool Closed);

    /// <summary>A part of the face with its glyphs, ready to draw.</summary>
    private readonly record struct Drawn(WGVisorPart Part, List<string> Left, List<string> Right, Color Color, bool Blinks);

    private WGVisorPicture Draw(WGVisorMoodPrototype mood, bool still)
    {
        var face = _design.FaceOf(mood, _prototypes);
        var parts = Parts(face, mood);
        var spots = Spots(Dimmed(face.Screen ?? _design.Screen, mood.Dim));
        var picture = new WGVisorPicture(_screen.Size);
        // A dark visor doesn't move.
        foreach (var moment in Moments(still || mood.Dim < 1f))
        {
            var lit = new byte[BodyRigRules.SheetBytes(_screen.Size)];
            var glow = new byte[lit.Length];
            foreach (var spot in spots)
            {
                var (color, glows) = Paint(spot, parts, moment);
                Put(glows ? glow : lit, spot.Index, color);
            }

            picture.Lit.Add(lit);
            picture.Glow.Add(glow);
            picture.Delays.Add(moment.Time);
        }

        return picture;
    }
    private List<Moment> Moments(bool still)
    {
        var moments = new List<Moment>();
        if (still || _design.Idle == WGVisorIdle.None)
        {
            moments.Add(new Moment(OpenTime, -1f, false));
            if (!still && _design.Blink)
                moments.Add(new Moment(BlinkTime, -1f, true));
            return moments;
        }

        for (var i = 0; i < Steps; i++)
        {
            var phase = (float) i / Steps;
            var blinks = _design.Blink && i == BlinkStep;
            moments.Add(new Moment(blinks ? StepTime - BlinkTime : StepTime, phase, false));
            if (blinks)
                moments.Add(new Moment(BlinkTime, phase, true));
        }

        return moments;
    }

    /// <summary>The parts with something to draw, the eyes last so they lie on top.</summary>
    private List<Drawn> Parts(WGVisorFace face, WGVisorMoodPrototype mood)
    {
        var parts = new List<Drawn>();
        var own = _design.MoodColors ? mood.Color ?? _design.Face : _design.Face;
        for (var i = WGVisorFace.PartCount - 1; i >= 0; i--)
        {
            var part = face.Part(i);
            if (!_prototypes.TryIndex<WGVisorGlyphPrototype>(part.Shape, out var left))
                continue;

            var right = !part.Even && _prototypes.TryIndex<WGVisorGlyphPrototype>(part.Other, out var other) ? other : left;
            parts.Add(new Drawn(part, left.Rows, right.Rows, Dimmed(part.Color ?? own, mood.Dim), i == WGVisorFace.Eyes));
        }

        return parts;
    }

    private static Color Dimmed(Color color, float dim)
    {
        return new Color(color.R * dim, color.G * dim, color.B * dim);
    }

    /// <summary>The pixels of the screen, with everything on them but the face.</summary>
    private List<Spot> Spots(Color tint)
    {
        var spots = new List<Spot>();
        foreach (var side in _screen.Sides)
        {
            foreach (var point in side.Points)
            {
                var rim = AtEdge(side.Inside, point.X, point.Y, _design.Rim);
                var color = rim ? _design.RimColor : Shaded(tint, side.Facing, point);
                spots.Add(new Spot(BodyRigRules.PixelIndex(_screen.Size, side.Facing, point.X, point.Y), side, point, color, rim));
            }
        }

        return spots;
    }

    /// <summary>Whether something outside is within a number of steps.</summary>
    private bool AtEdge(bool[] inside, int x, int y, int steps)
    {
        var size = _screen.Size;
        for (var step = 1; step <= steps; step++)
        {
            if (Outside(x - step, y) || Outside(x + step, y) || Outside(x, y - step) || Outside(x, y + step))
                return true;
        }

        return false;

        bool Outside(int px, int py) => px < 0 || py < 0 || px >= size || py >= size || !inside[py * size + px];
    }

    /// <summary>The screen with its scanlines and the light on the glass.</summary>
    private Color Shaded(Color tint, int facing, WGVisorPoint point)
    {
        if (point.Y % 2 == 1)
            tint = Dimmed(tint, 1f - 0.05f * _design.Scanlines);

        var across = facing is WGVisorScreen.East or WGVisorScreen.West ? -MathF.Abs(point.Out) : point.Out;
        var band = across + point.Row * 0.8f;
        return band is > -1f and < -0.72f or > -0.6f and < -0.5f
            ? Color.InterpolateBetween(tint, Color.White, 0.05f * _design.Shine)
            : tint;
    }

    /// <summary>The color of a pixel in a moment, and whether it glows.</summary>
    private (Color Color, bool Glows) Paint(Spot spot, List<Drawn> parts, Moment moment)
    {
        if (spot.Rim)
            return (spot.Color, _design.Glow);

        var color = spot.Color;
        var glows = _design.Glow;
        var wave = moment.Phase * MathF.Tau;
        if (_design.Idle == WGVisorIdle.Scan && (int) ((spot.Point.Row + 1f) / 2f * Steps) == (int) MathF.Round(moment.Phase * Steps))
            color = Color.InterpolateBetween(color, _design.Face, 0.25f);

        if (!spot.Side.HasFace)
            return (color, glows);

        foreach (var part in parts)
        {
            if (!Covers(part, spot, moment, wave))
                continue;

            color = _design.Idle == WGVisorIdle.Breathe ? Dimmed(part.Color, 0.8f + 0.2f * MathF.Cos(wave)) : part.Color;
            glows = part.Part.Glow || _design.Glow;
        }

        return (color, glows);
    }

    /// <summary>Whether a part of the face has a pixel there.</summary>
    private bool Covers(Drawn drawn, Spot spot, Moment moment, float wave)
    {
        var part = drawn.Part;

        // From the side a pair keeps the width it has from the front, while a mouth runs along the head.
        var stretch = spot.Side.Stretch;
        var step = _design.Pixel / stretch;
        var across = (MathF.Floor(spot.Point.Across / step + 0.001f) + 0.5f) * step;
        var down = (MathF.Floor(spot.Point.Down / _design.Pixel + 0.001f) + 0.5f) * _design.Pixel - part.Drop;
        if (_design.Idle == WGVisorIdle.Bob)
            down -= MathF.Round(MathF.Sin(wave));
        if (_design.Idle == WGVisorIdle.Sway)
            across -= MathF.Round(MathF.Sin(wave));

        across -= part.Side;
        // Closed eyes are a single row of pixels.
        var closed = moment.Closed && drawn.Blinks;
        if (closed && (down < 0f || down >= _design.Pixel))
            return false;

        if (!part.Pair)
            return Has(drawn.Left, across, down, part, false, closed);

        // Both of a pair are looked up from the middle outward, so an even one is even to the pixel.
        var right = across > 0f;
        var outward = (MathF.Abs(across) - part.Spacing) * stretch;
        return Has(right ? drawn.Right : drawn.Left, -outward, down, part, right && !part.Even, closed);
    }

    /// <summary>Whether a glyph has a pixel at a point counted from its middle. Closed, it is a line.</summary>
    private static bool Has(List<string> rows, float across, float down, WGVisorPart part, bool flip, bool closed)
    {
        var size = part.Size / 10f;
        var width = rows[0].Length;
        if (closed)
            return MathF.Abs(across) < width * size / 2f;

        if (part.Turn != 0)
        {
            var (sin, cos) = MathF.SinCos(part.Turn * MathF.PI / 18f);
            (across, down) = (across * cos + down * sin, down * cos - across * sin);
        }

        var x = (int) MathF.Floor(across / size + width / 2f);
        var y = (int) MathF.Floor(down / size + rows.Count / 2f);
        if (x < 0 || y < 0 || x >= width || y >= rows.Count)
            return false;

        return rows[y][flip ? width - 1 - x : x] == '#';
    }
}
