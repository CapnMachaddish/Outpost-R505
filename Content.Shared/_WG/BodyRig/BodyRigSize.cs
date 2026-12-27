using System.Linq;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Body.Part;
using Content.Shared.Inventory;

namespace Content.Shared._WG.BodyRig;

/// <summary>What the size and make-up of a body's art come to in play, against a human's.</summary>
public static class BodyRigSize
{
    /// <summary>Counts what the parts of a body show, each by itself and all together.</summary>
    public static void Measure(BodyRigData rig)
    {
        rig.Measurements = Dimensions(rig);
        foreach (var part in rig.Parts)
        {
            part.Area = BodyRigRules.SolidPixels(part);
        }
    }

    /// <summary>Cache unscaled measurements on saved rigs and immutable editor snapshots only.</summary>
    public static BodyMeasurements Snapshot(BodyRigData rig) => rig.Measurements ??= Dimensions(rig);

    /// <summary>Apply the same validated sliders to stock and custom previews.</summary>
    public static CharacterSizeMetrics Preview(BodyRigData? rig, (float Width, float Height) scale, float density = 1f)
        => (rig == null ? BodyMeasurements.Standard : Snapshot(rig)).Scale(scale) with { Density = WGBodyDensity.Validate(density) };

    /// <summary>All frames limit rendering. Temporary poses do not affect gameplay measurements.</summary>
    public static BodyMeasurements Dimensions(BodyRigData rig)
    {
        if (rig.Measurements is { } known)
            return known;

        var bounds = CharacterFrame.Minimum;
        var most = Shown(rig, ref bounds);
        foreach (var animation in rig.Animations)
        {
            var temporary = animation.Trigger == BodyRigTrigger.Pose && !animation.Stays;
            if (temporary && rig.Canvas == BodyRigRules.FrameSize)
                continue;

            foreach (var frame in animation.Frames)
            {
                var next = Shown(BodyRigPose.Apply(rig, frame), ref bounds);
                if (!temporary)
                    most = new BodyMeasurements(Math.Max(most.Pixels, next.Pixels), Math.Max(most.Solid, next.Solid),
                        Math.Max(most.Width, next.Width), Math.Max(most.Height, next.Height));
            }
        }

        return most with { Frame = bounds };
    }

    private struct PixelBounds(int side)
    {
        private int _left = side, _top = side, _right = -1, _bottom = -1;

        public int Width => _right - _left + 1;
        public int Height => _bottom - _top + 1;

        public void Include(int x, int y)
        {
            _left = Math.Min(_left, x);
            _right = Math.Max(_right, x);
            _top = Math.Min(_top, y);
            _bottom = Math.Max(_bottom, y);
        }
    }

    private enum Pixel : byte { Empty, Faint, Ornament, Physical }

    /// <summary>Count overlapping layers once, keeping the strongest coverage at each pixel.</summary>
    private static BodyMeasurements Shown(BodyRigData rig, ref CharacterFrame bounds)
    {
        var side = rig.Canvas;
        var shown = new Pixel[BodyRigRules.SheetBytes(side) / 4];
        var core = BodyRigRules.Core(rig);
        for (var index = 0; index < rig.Parts.Count; index++)
        {
            var part = rig.Parts[index];
            var physical = part.Kind != BodyRigKind.None || (core & (1UL << index)) != 0;
            var opaque = physical ? Pixel.Physical : Pixel.Ornament;
            for (var i = 3; i < part.Pixels.Length; i += 4)
            {
                var alpha = part.Pixels[i];
                if (alpha == 0)
                    continue;

                var pixel = alpha >= BodyRigRules.SolidAlpha ? opaque : Pixel.Faint;
                if (pixel > shown[i / 4])
                    shown[i / 4] = pixel;
            }
        }

        var visible = 0;
        var solid = 0;
        var width = 0;
        var height = 0;
        for (var facing = 0; facing < BodyRigRules.Facings; facing++)
        {
            var art = new PixelBounds(side);
            var body = new PixelBounds(side);
            for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var pixel = shown[BodyRigRules.PixelIndex(side, facing, x, y) / 4];
                if (pixel == Pixel.Empty)
                    continue;

                art.Include(x, y);
                if (pixel == Pixel.Faint)
                    continue;

                visible++;
                if (pixel == Pixel.Physical)
                {
                    solid++;
                    body.Include(x, y);
                }
            }

            bounds = new CharacterFrame(Math.Max(bounds.Width, art.Width), Math.Max(bounds.Height, art.Height));
            width = Math.Max(width, body.Width);
            height = Math.Max(height, body.Height);
        }

        return new BodyMeasurements(visible, solid, width, height);
    }

    /// <summary>How many pixels a part shows over all facings.</summary>
    public static int Area(BodyRigPart part)
    {
        return part.Area ?? BodyRigRules.SolidPixels(part);
    }

    /// <summary>
    /// How tough a limb is for its kind: what it takes before it is cut off, to a human's. A larger limb takes more in
    /// steps; a smaller one takes as much as a human's.
    /// </summary>
    public static float Toughness(BodyRigPart part)
    {
        return Math.Max(1f, LimbSize(part));
    }

    /// <summary>A limb's size for its kind in steps, to a human's. A part that isn't a limb has no size.</summary>
    public static float LimbSize(BodyRigPart part)
    {
        // What the human's limb of its kind shows. There is no human tail or segment: an arm with its hand, a torso's half.
        var human = part.Kind switch
        {
            BodyRigKind.Arm => 64f,
            BodyRigKind.Hand => 45f,
            BodyRigKind.Leg => 99f,
            BodyRigKind.Foot => 68f,
            BodyRigKind.Tail => 110f,
            BodyRigKind.Segment => 240f,
            _ => 0f,
        };

        var area = Area(part);
        if (human <= 0f || area <= 0)
            return 1f;

        return (area / human) switch
        {
            < 0.4f => 0.6f,
            < 0.7f => 0.8f,
            < 1.6f => 1f,
            < 3f => 1.25f,
            _ => 1.5f,
        };
    }

    /// <summary>The slots a body was made with nothing to wear them on, beyond gloves and shoes, which go by its limbs.</summary>
    public static SlotFlags ClosedSlots(BodyRigData rig)
    {
        var closed = SlotFlags.NONE;

        // It still breathes, sees and hears, with the head that isn't drawn: masks, glasses and headsets go on.
        if (BodyRigRules.Count(rig, BodyRigKind.Head) == 0)
            closed |= SlotFlags.HEAD | SlotFlags.BALACLAVA | SlotFlags.HELMETCOVER | SlotFlags.HELMETATTACHMENT;

        if (BodyRigRules.Limbs(rig, BodyPartType.Arm, BodyPartSymmetry.Left).Count == 0)
            closed |= SlotFlags.ARMBANDLEFT;

        if (BodyRigRules.Limbs(rig, BodyPartType.Arm, BodyPartSymmetry.Right).Count == 0)
            closed |= SlotFlags.ARMBANDRIGHT;

        return closed;
    }

    /// <summary>
    /// The human parts armour in a warped slot must be made for to protect a part. Null where that goes by its type, as
    /// for any limb that isn't a tail or a segment; empty where it is bare and nothing protects it.
    /// </summary>
    public static BodyPartType[]? Protects(BodyRigPart part, int slot)
    {
        var wear = part.Wears[slot];
        if (part.Kind is BodyRigKind.Tail or BodyRigKind.Segment)
            return Protects(wear);

        var bare = wear == BodyRigWear.None
                   || wear != BodyRigWear.Under
                   && !BodyRigRules.Covers(slot, wear)
                   && BodyRigRules.Covers(slot, BodyRigRules.DefaultWear(part.Kind, part.Side));
        return bare ? Array.Empty<BodyPartType>() : null;
    }

    /// <summary>
    /// The human parts armour must be made for to protect a tail or segment that wears its slot like this: what it is
    /// drawn in, so a vest leaves what is wrapped in trousers bare. Empty if nothing protects it.
    /// </summary>
    public static BodyPartType[] Protects(BodyRigWear wear)
    {
        return wear switch
        {
            BodyRigWear.None => Array.Empty<BodyPartType>(),
            BodyRigWear.Wrap => new[] { BodyPartType.Torso, BodyPartType.Leg },
            BodyRigWear.Head => new[] { BodyPartType.Head },
            BodyRigWear.LArm or BodyRigWear.RArm => new[] { BodyPartType.Arm },
            BodyRigWear.LHand or BodyRigWear.RHand => new[] { BodyPartType.Hand },
            BodyRigWear.LLeg or BodyRigWear.RLeg => new[] { BodyPartType.Leg },
            BodyRigWear.LFoot or BodyRigWear.RFoot => new[] { BodyPartType.Foot },
            _ => new[] { BodyPartType.Torso },
        };
    }
}
