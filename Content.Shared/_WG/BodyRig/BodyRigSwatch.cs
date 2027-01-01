using System.Linq;
using Robust.Shared.Utility;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// The cloth of a garment's legs: for each facing and each of <see cref="BodyRigFabric"/>'s tones, the pixel of the worn
/// sprite that has it. A clothing map moves pixels of the facing it is for, so each facing needs its own.
/// </summary>
public sealed class BodyRigSwatch
{
    private const int Frame = BodyRigRules.FrameSize;

    /// <summary>How opaque a pixel of cloth is at least.</summary>
    private const int MinAlpha = 200;

    /// <summary>The fewest pixels on the legs to tell the cloth by.</summary>
    private const int MinPixels = 20;

    /// <summary>The share of a leg above its boots, where the trim is looked for and colours count double.</summary>
    private const double Thigh = 0.7;

    /// <summary>The most colours of one cloth differ, by their hue and by how light they are.</summary>
    private const double ClothHue = 0.17;

    private const double ClothLight = 95;

    /// <summary>The least the trim differs from the cloth, in either.</summary>
    private const double TrimHue = 0.24;

    private const double TrimLight = 70;

    /// <summary>Darker than this it is an outline rather than trim.</summary>
    private const double TrimDarkest = 38;

    /// <summary>The share of the legs the trim is at least, and the facings it is seen in.</summary>
    private const double TrimShare = 0.11;

    private const int TrimFacings = 3;

    /// <summary>How much worse the colour of a pixel beside the legs has to be before one on them is taken.</summary>
    private const double OffLegs = 18;

    private readonly int[] _texels = new int[BodyRigRules.Facings * BodyRigFabric.Tones * 2];

    private BodyRigSwatch()
    {
    }

    /// <summary>The pixel (y * 32 + x) of a facing's sprite that has a tone, or -1 for a sprite with nothing in it.</summary>
    public int Texel(int facing, int tone)
    {
        return _texels[facing * BodyRigFabric.Tones * 2 + tone];
    }

    /// <summary>The cloth of a worn sprite, or null when there is too little on the legs to tell.</summary>
    /// <param name="facings">Its first frame in each facing, 32x32 straight-alpha RGBA.</param>
    public static BodyRigSwatch? Of(IReadOnlyList<byte[]> facings, BodyRigHuman human)
    {
        var colours = Colours(facings, human);
        if (colours.Sum(colour => colour.Count) < MinPixels)
            return null;

        var cloth = Family(colours, _ => true);
        var tones = Ramp(cloth);
        var trim = Trim(colours, cloth, tones[BodyRigFabric.Tones / 2]) ?? tones;
        var swatch = new BodyRigSwatch();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var tone = 0; tone < BodyRigFabric.Tones; tone++)
            {
                swatch._texels[f * BodyRigFabric.Tones * 2 + tone] = Find(facings[f], human, f, tones[tone]);
                swatch._texels[f * BodyRigFabric.Tones * 2 + BodyRigFabric.Tones + tone] = Find(facings[f], human, f, trim[tone]);
            }
        }

        return swatch;
    }

    /// <summary>A colour of the legs.</summary>
    private sealed class Colour
    {
        public int R;
        public int G;
        public int B;

        /// <summary>How many pixels have it, how many of those are above the boots, and in which facings.</summary>
        public int Count;

        public int High;

        public int Facings;

        public double Light => R * 0.299 + G * 0.587 + B * 0.114;

        /// <summary>Its red and blue next to its light, steady where it is too dark for a hue.</summary>
        private (double Red, double Blue) Chroma => ((R - Light) / (Light + 50), (B - Light) / (Light + 50));

        /// <summary>How much it counts in telling what the cloth is: what is nearly black is mostly outlines.</summary>
        public double Weight
        {
            get
            {
                var (red, blue) = Chroma;
                return (Count + High) / 2.0
                       * Math.Clamp((Light - 10) / 45, 0.12, 1)
                       * (1 + Math.Min(Math.Sqrt(red * red + blue * blue), 1) / 2);
            }
        }

        public double Hue(Colour other)
        {
            var (red, blue) = Chroma;
            var (otherRed, otherBlue) = other.Chroma;
            return Math.Sqrt((red - otherRed) * (red - otherRed) + (blue - otherBlue) * (blue - otherBlue));
        }
    }

    private static List<Colour> Colours(IReadOnlyList<byte[]> facings, BodyRigHuman human)
    {
        var found = new Dictionary<int, Colour>();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            int top = Frame, bottom = -1;
            for (var i = 0; i < Frame * Frame; i++)
            {
                if (BodyRigFabric.IsLeg(human, f, i))
                    (top, bottom) = (Math.Min(top, i / Frame), Math.Max(bottom, i / Frame));
            }

            var boots = top + (int) Math.Round((bottom - top + 1) * Thigh);
            for (var i = 0; i < Frame * Frame; i++)
            {
                if (!BodyRigFabric.IsLeg(human, f, i) || facings[f][i * 4 + 3] < MinAlpha)
                    continue;

                var (r, g, b) = (facings[f][i * 4], facings[f][i * 4 + 1], facings[f][i * 4 + 2]);
                var colour = found.GetOrNew(r << 16 | g << 8 | b);
                (colour.R, colour.G, colour.B) = (r, g, b);
                colour.Count++;
                if (i / Frame >= boots)
                    continue;

                colour.High++;
                colour.Facings |= 1 << f;
            }
        }

        var colours = new List<Colour>(found.Values);
        colours.Sort((a, b) => (a.R << 16 | a.G << 8 | a.B).CompareTo(b.R << 16 | b.G << 8 | b.B));
        return colours;
    }

    /// <summary>Of some colours those that are shades of one, of which there is most.</summary>
    private static List<Colour> Family(List<Colour> colours, Predicate<Colour> wanted)
    {
        var best = new List<Colour>();
        var most = -1.0;
        foreach (var seed in colours)
        {
            if (!wanted(seed))
                continue;

            var family = colours.FindAll(colour => wanted(colour)
                && colour.Hue(seed) < ClothHue
                && Math.Abs(colour.Light - seed.Light) < ClothLight);
            var weight = family.Sum(colour => colour.Weight);
            if (weight > most)
                (best, most) = (family, weight);
        }

        return best;
    }

    /// <summary>The tones of some shades: the middle one is what most of it is, and the others aren't far from that.</summary>
    private static Colour[] Ramp(List<Colour> family)
    {
        var shades = family.OrderBy(shade => shade.Light).ToList();
        var total = shades.Sum(shade => shade.Count);
        var middle = At(0.55);
        return new[] { Near(0.04, 75, 0), Near(0.22, 40, 0), middle, Near(0.84, 0, 32), Near(0.95, 0, 58) };

        Colour At(double share)
        {
            var left = (int) (share * total);
            foreach (var shade in shades)
            {
                if (left < shade.Count)
                    return shade;

                left -= shade.Count;
            }

            return shades[^1];
        }

        Colour Near(double share, double darker, double lighter)
        {
            var light = Math.Clamp(At(share).Light, middle.Light - darker, middle.Light + lighter);
            var near = middle;
            foreach (var shade in shades)
            {
                if (Math.Abs(shade.Light - light) < Math.Abs(near.Light - light))
                    near = shade;
            }

            return near;
        }
    }

    /// <summary>The tones of a second colour, if the legs have one that is meant to be seen.</summary>
    private static Colour[]? Trim(List<Colour> colours, List<Colour> cloth, Colour tone)
    {
        var family = Family(colours, colour => !cloth.Contains(colour)
            && colour.Light > TrimDarkest
            && (colour.Hue(tone) > TrimHue || Math.Abs(colour.Light - tone.Light) > TrimLight));
        var high = family.Sum(colour => colour.High);
        var all = colours.Sum(colour => colour.High);
        var seen = Enumerable.Range(0, BodyRigRules.Facings).Count(f => family.Exists(colour => (colour.Facings & 1 << f) != 0));
        return high >= all * TrimShare && seen >= TrimFacings ? Ramp(family) : null;
    }

    /// <summary>The pixel of a facing nearest to a colour, on the legs where there is one as good.</summary>
    private static int Find(byte[] pixels, BodyRigHuman human, int facing, Colour colour)
    {
        var found = -1;
        var best = double.PositiveInfinity;
        for (var i = 0; i < Frame * Frame; i++)
        {
            if (pixels[i * 4 + 3] < MinAlpha)
                continue;

            var r = pixels[i * 4] - colour.R;
            var g = (pixels[i * 4 + 1] - colour.G) * 1.2;
            var b = pixels[i * 4 + 2] - colour.B;
            var distance = Math.Sqrt(r * r + g * g + b * b) + (BodyRigFabric.IsLeg(human, facing, i) ? 0 : OffLegs);
            if (distance < best)
                (found, best) = (i, distance);
        }

        return found;
    }
}
