using System.Numerics;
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
    private const float BlinkTime = 0.15f, OpenTime = 4.2f;

    // By the speed and the strength of the idle animation, 1 to 3. At the fastest a face still changes no more than three times
    // a second. They take no more frames.
    private static readonly float[] StepTimes = { 0.9f, 0.6f, 0.35f };
    private static readonly float[] Dimming = { 0.1f, 0.2f, 0.35f };
    private static readonly float[] Shifts = { 0.6f, 1f, 2f };
    private static readonly float[] LineLight = { 0.12f, 0.25f, 0.5f };

    private static readonly Color SpeckColor = Color.FromHex("#bec8d2");

    /// <summary>How bright the brightest pixel of a visor without a face of its own is in the color of a mood.</summary>
    private const float ArtLight = 0.8f;

    /// <summary>What decides for a point on a line between two pixels.</summary>
    private const float Nudge = 0.001f;

    private readonly IPrototypeManager _prototypes;
    private readonly WGVisorDesign _design;
    private readonly WGVisorScreen _screen;
    private WGVisorMotion _motion;

    /// <summary>The color of the light in a screen that has some of its own.</summary>
    private Color _light;

    private WGVisorRaster(WGVisorDesign design, WGVisorScreen screen, IPrototypeManager prototypes)
    {
        _design = design;
        _screen = screen;
        _prototypes = prototypes;
        _motion = new WGVisorMotion(design.Idle, design.Speed, design.Strength);
        _light = design.Face;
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
        foreach (var spot in new WGVisorRaster(design, screen, prototypes).Spots(design.Screen, 0))
        {
            if (spot.Color.A > 0f)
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

    /// <summary>A pixel of the face, which is one or more of the screen, on one side and in one part.</summary>
    private readonly record struct Cell(WGVisorSide Side, int Part, int Across, int Down);

    /// <summary>How far a face is moved, and the pixels its glyphs would lose there.</summary>
    private readonly record struct Place(Vector2 Shift, HashSet<Cell> Kept);

    /// <summary>Where the idle animation puts the face, by how far it would move it.</summary>
    private readonly Dictionary<Vector2, Place> _places = new();

    private WGVisorPicture Draw(WGVisorMoodPrototype mood, bool still)
    {
        var face = _design.FaceOf(mood, _prototypes);
        var parts = Parts(face, mood);
        _motion = _design.MotionOf(mood, _prototypes);
        // The color of the eyes, or of what there is without them.
        _light = parts.Count > 0 ? parts[^1].Color : Dimmed(_design.Face, mood.Dim);
        var tint = Dimmed(face.Screen ?? _design.Screen, mood.Dim);
        var spots = Spots(tint, 0);
        var picture = new WGVisorPicture(_screen.Size);
        var last = 0;
        // A dark visor doesn't move.
        foreach (var moment in Moments(still || mood.Dim < 1f))
        {
            // Nanites are never where they were.
            var step = moment.Phase > 0f ? (int) MathF.Round(moment.Phase * Steps) : 0;
            if (_design.Material == WGVisorMaterial.Nanites && step != last)
                spots = Spots(tint, step);
            last = step;

            var lit = new byte[BodyRigRules.SheetBytes(_screen.Size)];
            var glow = new byte[lit.Length];
            var place = PlaceAt(parts, spots, Shift(moment));
            foreach (var spot in spots)
            {
                var (color, glows) = Paint(spot, parts, moment, step, place);
                if (color.A > 0f)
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
        var stepTime = StepTimes[_motion.Speed - 1];
        if (still || _motion.Idle == WGVisorIdle.None)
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
            moments.Add(new Moment(blinks ? stepTime - BlinkTime : stepTime, phase, false));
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
    /// <param name="step">The step of the idle animation, which moves some materials.</param>
    private List<Spot> Spots(Color tint, int step)
    {
        var spots = new List<Spot>();
        foreach (var side in _screen.Sides)
        {
            foreach (var point in side.Points)
            {
                var rim = AtEdge(side, point.X, point.Y, _design.Rim);
                var color = rim ? _design.RimColor : Shaded(tint, side.Facing, point, step);
                spots.Add(new Spot(BodyRigRules.PixelIndex(_screen.Size, side.Facing, point.X, point.Y), side, point, color, rim));
            }
        }

        return spots;
    }

    /// <summary>Whether something outside is within a number of steps.</summary>
    private bool AtEdge(WGVisorSide side, int x, int y, int steps)
    {
        var inside = side.Inside;
        var size = _screen.Size;
        for (var step = 1; step <= steps; step++)
        {
            if (Outside(x, y - step) || Outside(x, y + step) || !side.IsThin && (Outside(x - step, y) || Outside(x + step, y)))
                return true;
        }

        return false;

        bool Outside(int px, int py) => px < 0 || py < 0 || px >= size || py >= size || !inside[py * size + px];
    }

    /// <summary>The screen with its scanlines and what its material does to it. Nothing where one lets the head through.</summary>
    private Color Shaded(Color tint, int facing, WGVisorPoint point, int step)
    {
        if (point.Y % 2 == 1)
            tint = Dimmed(tint, 1f - 0.05f * _design.Scanlines);

        switch (_design.Material)
        {
            case WGVisorMaterial.Nanites:
                var speck = Speck(point, facing, step);
                if (speck > 0.55f)
                    return Color.InterpolateBetween(tint, SpeckColor, 0.06f * _design.Shine * speck);

                return speck < 0.25f ? Dimmed(tint, 0.65f) : tint;
            case WGVisorMaterial.Tube:
                var edge = Edge(point);
                tint = Dimmed(Color.InterpolateBetween(tint, _light, 0.045f * _design.Shine * (1f - edge)), 1f - 0.45f * edge);
                return point.Out is > -0.62f and < -0.3f && point.Row is > -0.75f and < -0.45f
                    ? Color.InterpolateBetween(tint, Color.White, 0.05f * _design.Shine)
                    : tint;
            case WGVisorMaterial.Matrix:
                return point.X % 2 == 0 && point.Y % 2 == 0
                    ? Color.InterpolateBetween(tint, _light, 0.03f * _design.Shine)
                    : Dimmed(tint, 0.6f);
            case WGVisorMaterial.Hologram:
                return point.Y % 2 == 1 ? Color.Transparent : Color.InterpolateBetween(tint, _light, 0.1f + 0.03f * _design.Shine);
            default:
                var across = facing is WGVisorScreen.East or WGVisorScreen.West ? -MathF.Abs(point.Out) : point.Out;
                var band = across + point.Row * 0.8f;
                return band is > -1f and < -0.72f or > -0.6f and < -0.5f
                    ? Color.InterpolateBetween(tint, Color.White, 0.05f * _design.Shine)
                    : tint;
        }
    }

    /// <summary>The face as its material shows it.</summary>
    private Color OnMaterial(Color color, int facing, WGVisorPoint point, int step)
    {
        return _design.Material switch
        {
            WGVisorMaterial.Nanites => Dimmed(color, 0.72f + 0.28f * Speck(point, facing, step)),
            WGVisorMaterial.Tube => Dimmed(color, 1f - 0.25f * Edge(point)),
            WGVisorMaterial.Matrix when point.X % 2 == 1 && point.Y % 2 == 1 => Dimmed(color, 0.55f),
            WGVisorMaterial.Hologram when point.Y % 2 == 1 => Dimmed(color, 0.7f),
            _ => color,
        };
    }

    /// <summary>How far a pixel is from the middle, 1 being the edge.</summary>
    private static float Edge(WGVisorPoint point)
    {
        return MathF.Min(1f, point.Out * point.Out + point.Row * point.Row);
    }

    /// <summary>A number from 0 to 1 for a pixel that looks like chance and is always the same.</summary>
    private static float Speck(WGVisorPoint point, int facing, int step)
    {
        unchecked
        {
            var value = (uint) (point.X * 374761393 + point.Y * 668265263 + (facing * 7 + step) * 1103515245);
            value = (value ^ (value >> 13)) * 1274126177u;
            return ((value ^ (value >> 16)) & 255) / 255f;
        }
    }

    /// <summary>The color of a pixel in a moment, and whether it glows.</summary>
    private (Color Color, bool Glows) Paint(Spot spot, List<Drawn> parts, Moment moment, int step, Place place)
    {
        if (spot.Rim)
            return (spot.Color, _design.Glow);

        var color = spot.Color;
        var glows = _design.Glow;
        var wave = moment.Phase * MathF.Tau;
        if (_motion.Idle == WGVisorIdle.Scan && color.A > 0f && moment.Phase >= 0f && (int) ((spot.Point.Row + 1f) / 2f * Steps) == step)
            color = Color.InterpolateBetween(color, _design.Face, LineLight[_motion.Strength - 1]);

        if (!spot.Side.HasFace)
            return (color, glows);

        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (!Covers(part, i, spot, place, moment.Closed && part.Blinks))
                continue;

            var dimming = Dimming[_motion.Strength - 1];
            color = OnMaterial(part.Color, spot.Side.Facing, spot.Point, step);
            if (_motion.Idle == WGVisorIdle.Breathe && moment.Phase >= 0f)
                color = Dimmed(color, 1f - dimming + dimming * MathF.Cos(wave));
            glows = part.Part.Glow || _design.Glow;
        }

        return (color, glows);
    }

    /// <summary>Whether a part of the face has a pixel there.</summary>
    private bool Covers(Drawn drawn, int index, Spot spot, Place place, bool closed)
    {
        var cell = CellAt(spot.Side, index, spot.Point.Across, spot.Point.Down, Nudge, Nudge);
        return Covers(drawn, cell, place.Shift, closed) || !closed && place.Kept.Contains(cell);
    }

    private Cell CellAt(WGVisorSide side, int part, float across, float down, float nudgeAcross, float nudgeDown)
    {
        var width = _design.Pixel / side.Stretch;
        return new Cell(side, part, (int) MathF.Floor(across / width + nudgeAcross), (int) MathF.Floor(down / _design.Pixel + nudgeDown));
    }

    /// <summary>How far the idle animation moves the face.</summary>
    private Vector2 Shift(Moment moment)
    {
        if (moment.Phase < 0f)
            return Vector2.Zero;

        var by = MathF.Round(MathF.Sin(moment.Phase * MathF.Tau) * Shifts[_motion.Strength - 1]);
        return _motion.Idle switch
        {
            WGVisorIdle.Bob => new Vector2(0f, by),
            WGVisorIdle.Sway => new Vector2(by, 0f),
            _ => Vector2.Zero,
        };
    }

    /// <summary>
    /// The place for a face that the idle animation would move so far. It stops where a part of it would mostly leave the screen,
    /// as a mouth near the lower edge does.
    /// </summary>
    private Place PlaceAt(List<Drawn> parts, List<Spot> spots, Vector2 shift)
    {
        if (_places.TryGetValue(shift, out var known))
            return known;

        var place = new Place(shift, Kept(parts, shift));
        if (shift != Vector2.Zero)
        {
            var rest = CountOf(parts, spots, PlaceAt(parts, spots, Vector2.Zero));
            foreach (var (part, count) in CountOf(parts, spots, place))
            {
                if (count * 2 >= rest[part])
                    continue;

                place = PlaceAt(parts, spots, shift - new Vector2(MathF.Sign(shift.X), MathF.Sign(shift.Y)));
                break;
            }
        }

        _places[shift] = place;
        return place;
    }

    /// <summary>How many pixels of each part show on each side.</summary>
    private Dictionary<(WGVisorSide, int), int> CountOf(List<Drawn> parts, List<Spot> spots, Place place)
    {
        var counts = new Dictionary<(WGVisorSide, int), int>();
        foreach (var spot in spots)
        {
            if (spot.Rim || !spot.Side.HasFace)
                continue;

            for (var i = 0; i < parts.Count; i++)
            {
                var key = (spot.Side, i);
                counts[key] = counts.GetValueOrDefault(key) + (Covers(parts[i], i, spot, place, false) ? 1 : 0);
            }
        }

        return counts;
    }

    /// <summary>Whether the middle of a pixel of the face is on a part. From there to its edges it is all or nothing.</summary>
    private bool Covers(Drawn drawn, Cell cell, Vector2 shift, bool closed)
    {
        var part = drawn.Part;

        // From the side a pair keeps the width it has from the front, while a mouth runs along the head.
        var stretch = cell.Side.Stretch;
        var across = (cell.Across + 0.5f) * _design.Pixel / stretch - shift.X - part.Side * _screen.Spread.X;
        var down = (cell.Down + 0.5f) * _design.Pixel - shift.Y - part.Drop * _screen.Spread.Y;

        // Closed eyes are a single row of pixels.
        if (closed && (down < 0f || down >= _design.Pixel))
            return false;

        if (!part.Pair)
            return Has(drawn.Left, across, down, part, false, closed);

        // Both of a pair are looked up from the middle outward, so an even one is even to the pixel.
        var right = across > 0f;
        var outward = (MathF.Abs(across) - part.Spacing * _screen.Spread.X) * stretch;
        return Has(right ? drawn.Right : drawn.Left, -outward, down, part, right && !part.Even, closed);
    }

    /// <summary>
    /// The pixels that a glyph smaller than them would drop out of. Only the middle of each is looked at, which a line thinner
    /// than a pixel can pass by. A shrunken glyph keeps all of its own, and one drawn in coarse pixels does when less than a
    /// third of it would be left.
    /// </summary>
    private HashSet<Cell> Kept(List<Drawn> parts, Vector2 shift)
    {
        var kept = new HashSet<Cell>();
        var lost = new List<Cell>();
        foreach (var side in _screen.Sides)
        {
            if (!side.HasFace)
                continue;

            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i].Part;
                var size = part.Size / 10f;
                if (size >= _design.Pixel && (part.Pair || size >= _design.Pixel / side.Stretch))
                    continue;

                for (var half = part.Pair ? -1 : 0; half <= 1; half += 2)
                {
                    lost.Clear();
                    var count = 0;
                    var rows = half > 0 ? parts[i].Right : parts[i].Left;
                    var flip = half > 0 && !part.Even;
                    for (var y = 0; y < rows.Count; y++)
                    {
                        for (var x = 0; x < rows[y].Length; x++)
                        {
                            if (rows[y][flip ? rows[y].Length - 1 - x : x] != '#')
                                continue;

                            // From the side only one half of the face is seen.
                            var at = Middle(rows, x, y, part, half, side.Stretch) + shift;
                            if (side.Facing == WGVisorScreen.East && at.X > 0f || side.Facing == WGVisorScreen.West && at.X < 0f)
                                continue;

                            count++;
                            // One between two pixels goes to the upper and the outer, so that an even glyph stays even.
                            var outer = half > 0 || half == 0 && x * 2 + 1 > rows[y].Length;
                            var cell = CellAt(side, i, at.X, at.Y, outer ? Nudge : -Nudge, -Nudge);
                            if (!Covers(parts[i], cell, shift, false))
                                lost.Add(cell);
                        }
                    }

                    if (_design.Pixel == 1 && side.Stretch >= 1f || (count - lost.Count) * 3 < count)
                        kept.UnionWith(lost);
                    if (!part.Pair)
                        break;
                }
            }
        }

        return kept;
    }

    /// <summary>Where the middle of a pixel of a glyph is on the face.</summary>
    /// <param name="half">-1 for the left of a pair, 1 for the right, 0 for a single one.</param>
    private Vector2 Middle(List<string> rows, int x, int y, WGVisorPart part, int half, float stretch)
    {
        var size = part.Size / 10f;
        var across = (x + 0.5f - rows[0].Length / 2f) * size;
        var down = (y + 0.5f - rows.Count / 2f) * size;
        if (part.Turn != 0)
        {
            var (sin, cos) = MathF.SinCos(part.Turn * MathF.PI / 18f);
            (across, down) = (across * cos - down * sin, down * cos + across * sin);
        }

        if (half != 0)
            across = half * (part.Spacing * _screen.Spread.X - across / stretch);

        return new Vector2(across + part.Side * _screen.Spread.X, down + part.Drop * _screen.Spread.Y);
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
