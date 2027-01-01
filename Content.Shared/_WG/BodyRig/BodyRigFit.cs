using System.Linq;
using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>Which of a slot's items an anchor is for. The client tells from what an item already is.</summary>
[Serializable, NetSerializable]
public enum BodyRigItemKind : byte
{
    /// <summary>All of them, but for the kinds that have an anchor of their own.</summary>
    Any,

    Satchel,
    Duffel,

    /// <summary>Gas tanks and jetpacks, but for small tanks.</summary>
    Tank,

    /// <summary>A gun or a melee weapon worn whole, or a large one held in one hand.</summary>
    LongWeapon,

    Cloak,
    Scarf,

    /// <summary>A gun or a melee weapon held in both hands, which is drawn another way than in one.</summary>
    WieldedWeapon,

    /// <summary>A gas tank that fits in a pocket, which is drawn at the belt and not on the back.</summary>
    SmallTank,

    /// <summary>A gun or a melee weapon in one hand or suit storage that isn't a long one, such as a knife, a pistol or a crowbar.</summary>
    ShortWeapon,
}

/// <summary>Where an item is drawn among a body's parts.</summary>
[Serializable, NetSerializable]
public enum BodyRigOrder : byte
{
    /// <summary>Nothing said: over all of the body that isn't over clothing, or as the standing body has it.</summary>
    None,

    /// <summary>In a frame, that place whatever the standing body has.</summary>
    Top,

    /// <summary>Over a part, but under those drawn over that.</summary>
    Over,

    /// <summary>Under a part too.</summary>
    Under,
}

/// <summary>How an item's own long side lies before its anchor turns it.</summary>
[Serializable, NetSerializable]
public enum BodyRigLevel : byte
{
    /// <summary>Nothing said: as the item is drawn, or as the standing body has it.</summary>
    None,

    /// <summary>Level, however the item is drawn.</summary>
    Level,

    /// <summary>In a frame, as the item is drawn whatever the standing body has.</summary>
    AsDrawn,
}

/// <summary>What of a box an item is held to.</summary>
[Serializable, NetSerializable]
public enum BodyRigHold : byte
{
    Middle,
    Top,
    Bottom,
    Left,
    Right,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,

    /// <summary>The place where a hand holds the item is in the middle of the box.</summary>
    Grip,

    /// <summary>The same across, but the top of the item there is at the top of the box: in a mouth, what is thick hangs under the jaw.</summary>
    Mouth,
}

/// <summary>How an item's size goes by its box.</summary>
[Serializable, NetSerializable]
public enum BodyRigStretch : byte
{
    /// <summary>It doesn't: the item keeps its anchor's size.</summary>
    None,

    /// <summary>As large as fits, in its own shape.</summary>
    Fit,

    /// <summary>Filled, stretched one way more than the other if need be.</summary>
    Fill,

    /// <summary>A cloak hung over the body, no wider than that, and split where a tail comes out. Other items fill the box.</summary>
    Drape,

    /// <summary>A cloak left where it would be without the box, but split where a tail comes out. Other items are only left there.</summary>
    Split,
}

/// <summary>
/// Where on a body's canvas an item goes by what shows of it. One without a width is none: nothing said, or as the
/// standing body has it.
/// </summary>
/// <param name="RootX">For <see cref="BodyRigStretch.Drape"/> and <see cref="BodyRigStretch.Split"/>, the pixel of the canvas where the tail comes out; -1 to find it.</param>
[Serializable, NetSerializable]
public record struct BodyRigBox(
    int Left,
    int Top,
    int Width,
    int Height,
    BodyRigHold Hold = BodyRigHold.Middle,
    BodyRigStretch Stretch = BodyRigStretch.None,
    int RootX = -1,
    int RootY = -1)
{
    /// <summary>In a frame, no box whatever the standing body has.</summary>
    public static BodyRigBox NoBox => new(0, 0, -1, 0);

    public bool IsSet => Width > 0;

    /// <summary>Whether a cloak in it is split where a tail comes out.</summary>
    public bool Splits => Stretch is BodyRigStretch.Drape or BodyRigStretch.Split;

    /// <summary>Whether it says where a tail comes out.</summary>
    public bool HasRoot => RootX >= 0 && RootY >= 0;

    /// <summary>Whether it is <see cref="NoBox"/>.</summary>
    public bool IsNoBox => this == NoBox;

    /// <summary>The box on another canvas, or cut to it; none when nothing is left.</summary>
    public BodyRigBox Moved(int dx, int dy, int canvas)
    {
        if (!IsSet)
            return this;

        var left = Math.Clamp(Left + dx, 0, canvas);
        var top = Math.Clamp(Top + dy, 0, canvas);
        var width = Math.Clamp(Left + dx + Width, 0, canvas) - left;
        var height = Math.Clamp(Top + dy + Height, 0, canvas) - top;
        if (width <= 0 || height <= 0)
            return default;

        var (rootX, rootY) = (RootX + dx, RootY + dy);
        if (!HasRoot || rootX < 0 || rootY < 0 || rootX >= canvas || rootY >= canvas)
            rootX = rootY = -1;

        return this with { Left = left, Top = top, Width = width, Height = height, RootX = rootX, RootY = rootY };
    }

    /// <summary>The box as seen in a mirror that stands at half of this many pixels from the left.</summary>
    public BodyRigBox Mirrored(int axis)
    {
        if (!IsSet)
            return this;

        var hold = Hold switch
        {
            BodyRigHold.Left => BodyRigHold.Right,
            BodyRigHold.Right => BodyRigHold.Left,
            BodyRigHold.TopLeft => BodyRigHold.TopRight,
            BodyRigHold.TopRight => BodyRigHold.TopLeft,
            BodyRigHold.BottomLeft => BodyRigHold.BottomRight,
            BodyRigHold.BottomRight => BodyRigHold.BottomLeft,
            _ => Hold,
        };
        return this with { Left = axis - Left - Width, Hold = hold, RootX = HasRoot ? axis - 1 - RootX : -1 };
    }
}

/// <summary>What shows of an item from one side, in pixels from the middle of its sprite, down positive.</summary>
/// <param name="Min">The top left corner of it.</param>
/// <param name="Max">The bottom right corner.</param>
/// <param name="Points">The middles of its pixels.</param>
/// <param name="Grip">Where it is held, if it is.</param>
/// <param name="OnlyHand">The side of the one hand on it, for a weapon wielded that shows just that.</param>
/// <param name="Filled">The middles of the pixels that close its gaps.</param>
/// <param name="Long">The angle its long side lies at (<see cref="BodyRigGrip.LongAxis"/>); 0 for one that hangs, which is never turned level.</param>
public sealed record BodyRigItemArt(Vector2 Min, Vector2 Max, List<Vector2> Points, Vector2? Grip = null, double Long = 0, List<Vector2>? Filled = null, BodyRigSide? OnlyHand = null);

/// <summary>Puts items in their boxes, and works out what the parts over them hide.</summary>
public static class BodyRigFit
{
    /// <summary>How much more an item may be stretched one way than the other.</summary>
    public const float MaxSkew = 1.5f;

    /// <summary>The share of its pixels an item that can be a weapon has to show to go under parts.</summary>
    public const float MinSeen = 1 / 3f;

    /// <summary>How far from its grip an item's top still is over a mouth, in pixels.</summary>
    private const int MouthReach = 3;

    /// <summary>An item whose long side is less than this many degrees off level isn't turned, which would blur its pixels for nothing.</summary>
    private const int LeastSlant = 10;

    /// <summary>The kinds of items a slot tells apart, besides <see cref="BodyRigItemKind.Any"/>.</summary>
    public static BodyRigItemKind[] KindsOf(BodyRigAnchorSlot slot)
    {
        return slot switch
        {
            BodyRigAnchorSlot.Back => BackKinds,
            BodyRigAnchorSlot.SuitStorage => StorageKinds,
            BodyRigAnchorSlot.Neck => NeckKinds,
            BodyRigAnchorSlot.Hand => HandKinds,
            _ => Array.Empty<BodyRigItemKind>(),
        };
    }

    /// <summary>Whether a kind is only of guns and melee weapons.</summary>
    public static bool IsWeapon(BodyRigItemKind kind)
    {
        return kind is BodyRigItemKind.LongWeapon or BodyRigItemKind.ShortWeapon or BodyRigItemKind.WieldedWeapon;
    }

    private static readonly BodyRigItemKind[] BackKinds =
    {
        BodyRigItemKind.Satchel, BodyRigItemKind.Duffel, BodyRigItemKind.Tank, BodyRigItemKind.LongWeapon,
    };

    private static readonly BodyRigItemKind[] StorageKinds =
    {
        BodyRigItemKind.Tank, BodyRigItemKind.SmallTank, BodyRigItemKind.LongWeapon, BodyRigItemKind.ShortWeapon,
    };

    private static readonly BodyRigItemKind[] NeckKinds = { BodyRigItemKind.Cloak, BodyRigItemKind.Scarf };

    private static readonly BodyRigItemKind[] HandKinds = { BodyRigItemKind.LongWeapon, BodyRigItemKind.ShortWeapon, BodyRigItemKind.WieldedWeapon };

    /// <summary>
    /// Whether what sits in a slot is an item with art of its own, which can go in a box, under parts and be seen from
    /// another side. Hair carries markings, garments and anatomy are fitted in other ways, and gear on mounts is only moved.
    /// </summary>
    public static bool IsItem(BodyRigAnchorSlot slot)
    {
        return slot is not (BodyRigAnchorSlot.Hair or BodyRigAnchorSlot.Mount) && !BodyRigRules.IsAnatomy(slot) && !BodyRigRules.IsUnderwear(slot);
    }

    /// <summary>The middle of the human frame on the canvas, which items are placed from.</summary>
    public static Vector2 Middle(BodyRigData rig)
    {
        return new Vector2(rig.FrameX + BodyRigRules.FrameSize / 2f, rig.FrameY + BodyRigRules.FrameSize / 2f);
    }

    /// <summary>
    /// An item's place with its long side level, if it is to be, and with its box, if it has one, turned into a size and a
    /// move. What is said besides comes on top.
    /// </summary>
    /// <param name="art">What shows of the item from the side it is seen from.</param>
    public static BodyRigPlace Settle(BodyRigData rig, BodyRigAnchorSlot slot, BodyRigPlace place, BodyRigItemArt? art)
    {
        if (art == null || art.Points.Count == 0)
            return place;

        var moved = place.Move;
        if (place.Level == BodyRigLevel.Level && Math.Abs(art.Long) >= LeastSlant)
        {
            // About where it is held, or its middle, which stays where it is.
            var was = place;
            var angle = (int) Math.Round(art.Long);
            place.Turn += place.Flip ? angle : -angle;
            var held = art.Grip ?? (art.Min + art.Max) / 2;
            var by = was.Put(held) - place.Put(held);
            place.Move += new Vector2i((int) MathF.Round(by.X), (int) MathF.Round(by.Y));
        }

        if (!place.Box.IsSet || place.Box.Stretch == BodyRigStretch.Split)
            return place;

        if (place.Level == BodyRigLevel.Level)
            place.Move = moved;

        var box = place.Box;
        var room = new Vector2(box.Width, box.Height);
        var size = Vector2.Max(art.Max - art.Min, Vector2.One);
        var least = BodyRigRules.MinScaleOf(slot) / (float) BodyRigRules.FullScale;
        const float most = BodyRigRules.MaxScale / (float) BodyRigRules.FullScale;
        if (box.Stretch != BodyRigStretch.None)
        {
            // At its own size, turned as it is.
            var plain = place;
            plain.Scale = 0;
            var (low, high) = Bounds(plain, art);
            var turned = Vector2.Max(high - low, Vector2.One);
            var ways = room / turned;
            Vector2 scale;
            if (box.Stretch is BodyRigStretch.Fill or BodyRigStretch.Drape && place.Turn % 90 == 0)
            {
                // Along the item's own width and height, which a quarter turn swaps.
                scale = place.Turn / 90 % 2 == 0 ? ways : new Vector2(ways.Y, ways.X);
                scale = Vector2.Clamp(scale, new Vector2(least), new Vector2(most));
                var smaller = Math.Min(scale.X, scale.Y);
                scale = Vector2.Min(scale, new Vector2(smaller * MaxSkew));
            }
            else
            {
                scale = new Vector2(Math.Clamp(Math.Min(ways.X, ways.Y), least, most));
            }

            place.Stretch = scale;
        }

        var (min, max) = Bounds(place, art);
        var corner = new Vector2(box.Left, box.Top) - Middle(rig);
        var spare = room - (max - min);
        var across = box.Hold switch
        {
            BodyRigHold.Left or BodyRigHold.TopLeft or BodyRigHold.BottomLeft => 0f,
            BodyRigHold.Right or BodyRigHold.TopRight or BodyRigHold.BottomRight => 1f,
            _ => 0.5f,
        };
        var down = box.Hold switch
        {
            BodyRigHold.Top or BodyRigHold.TopLeft or BodyRigHold.TopRight or BodyRigHold.Mouth => 0f,
            BodyRigHold.Bottom or BodyRigHold.BottomLeft or BodyRigHold.BottomRight => 1f,
            _ => 0.5f,
        };
        var to = corner + spare * new Vector2(across, down) - min;
        if (box.Hold is BodyRigHold.Grip or BodyRigHold.Mouth && art.Grip is { } grip)
        {
            var held = place.Put(grip);
            to = corner + room / 2 - held;
            if (box.Hold == BodyRigHold.Mouth)
                to.Y = corner.Y - TopAt(place, art, held.X);
        }

        place.Move += new Vector2i((int) MathF.Round(to.X), (int) MathF.Round(to.Y));
        if (!BodyRigRules.MustShow(slot))
            return place;

        // The middle of what shows stays on the canvas, however far it is moved besides.
        var half = (min + max) / 2 + Middle(rig);
        place.Move = new Vector2i(
            (int) Math.Clamp(place.Move.X, MathF.Ceiling(-half.X), MathF.Floor(rig.Canvas - half.X)),
            (int) Math.Clamp(place.Move.Y, MathF.Ceiling(-half.Y), MathF.Floor(rig.Canvas - half.Y)));
        return place;
    }

    /// <summary>The corners of an item's art as a place turns and sizes it, before it is moved.</summary>
    private static (Vector2 Min, Vector2 Max) Bounds(BodyRigPlace place, BodyRigItemArt art)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var corner in new[] { art.Min, art.Max, new Vector2(art.Min.X, art.Max.Y), new Vector2(art.Max.X, art.Min.Y) })
        {
            var at = place.Put(corner);
            min = Vector2.Min(min, at);
            max = Vector2.Max(max, at);
        }

        return (min, max);
    }

    /// <summary>
    /// The top of what a mouth is around, at a place across a placed item. What sticks up from that only a pixel wide, such as
    /// a crossguard or a sight, isn't between the teeth.
    /// </summary>
    private static float TopAt(BodyRigPlace place, BodyRigItemArt art, float x)
    {
        var tops = new float[MouthReach * 2 + 1];
        Array.Fill(tops, float.MaxValue);
        foreach (var points in new[] { art.Points, art.Filled })
        {
            foreach (var point in points ?? new List<Vector2>())
            {
                var at = place.Put(point);
                if (Math.Abs(at.X - x) > MouthReach)
                    continue;

                var column = (int) MathF.Floor(at.X - x + 0.5f) + MouthReach;
                tops[column] = Math.Min(tops[column], at.Y);
            }
        }

        var top = float.MaxValue;
        for (var i = 1; i < tops.Length; i++)
        {
            top = Math.Min(top, Math.Max(tops[i - 1], tops[i]));
        }

        if (top == float.MaxValue)
            top = tops.Min();

        return top < float.MaxValue ? top - place.Size.Y / 2 : Bounds(place, art).Item1.Y;
    }

    /// <summary>How much of each pixel of the canvas is a part that can hold things.</summary>
    /// <inheritdoc cref="Cover"/>
    public static byte[] Holders(
        BodyRigData rig,
        bool[] showing,
        int facing,
        BodyRigFrame? frame = null,
        Vector2i[][]? moves = null,
        IReadOnlyList<(BodyRigFrame Frame, Vector2i[][] Moves)>? loops = null)
    {
        var holders = new byte[rig.Canvas * rig.Canvas];
        foreach (var part in FromHolders(rig, showing, facing))
        {
            // What is over a hand isn't it any more.
            Draw(rig, part, facing, frame, moves, loops, holders, BodyRigRules.Can(rig.Parts[part], BodyRigAbility.Holds));
        }

        return holders;
    }

    /// <summary>The showing parts that <see cref="Holders"/> goes by, back to front: the first that holds, and all over it.</summary>
    public static List<int> FromHolders(BodyRigData rig, bool[] showing, int facing)
    {
        var parts = new List<int>();
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            foreach (var part in BodyRigBaker.Ordered(rig, showing, facing, depth))
            {
                if (parts.Count > 0 || BodyRigRules.Can(rig.Parts[part], BodyRigAbility.Holds))
                    parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>The showing parts that <see cref="Cover"/> goes by, back to front: those over an item, for its order beside a part. Null for no order.</summary>
    public static List<int>? OverItem(BodyRigData rig, bool[] showing, int facing, BodyRigOrder order, int beside)
    {
        if (order is not (BodyRigOrder.Over or BodyRigOrder.Under) || beside < 0 || beside >= rig.Parts.Count)
            return null;

        var parts = new List<int>();
        var reached = false;
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            // A lost part keeps its place, so that an item doesn't come over the rest.
            foreach (var part in BodyRigBaker.Ordered(rig, Everything(rig), facing, depth))
            {
                reached |= part == beside;
                if (reached && showing[part] && (part != beside || order == BodyRigOrder.Under))
                    parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>
    /// How much of an item the parts over it hide at each pixel of the canvas, for its order beside a part; null for none.
    /// What is glassy hides little.
    /// </summary>
    /// <param name="showing">The parts that show.</param>
    /// <param name="moves">How far each part is from where it stands, by part and facing; null for a standing body.</param>
    /// <param name="frame">The frame the body is in, if any.</param>
    /// <param name="loops">The steps that loops show and how far they move each part.</param>
    public static byte[]? Cover(
        BodyRigData rig,
        bool[] showing,
        int facing,
        BodyRigOrder order,
        int beside,
        BodyRigFrame? frame = null,
        Vector2i[][]? moves = null,
        IReadOnlyList<(BodyRigFrame Frame, Vector2i[][] Moves)>? loops = null)
    {
        if (OverItem(rig, showing, facing, order, beside) is not { } parts)
            return null;

        var cover = new byte[rig.Canvas * rig.Canvas];
        foreach (var part in parts)
        {
            Draw(rig, part, facing, frame, moves, loops, cover, true);
        }

        return cover;
    }

    /// <summary>Lays a part over what is marked of the canvas, as it is in a frame and the steps of loops.</summary>
    /// <param name="mark">Whether it is marked itself, or takes away from what is under it.</param>
    private static void Draw(
        BodyRigData rig,
        int part,
        int facing,
        BodyRigFrame? frame,
        Vector2i[][]? moves,
        IReadOnlyList<(BodyRigFrame Frame, Vector2i[][] Moves)>? loops,
        byte[] canvas,
        bool mark)
    {
        var pixels = rig.Parts[part].Pixels;
        var by = moves?[part][facing] ?? Vector2i.Zero;
        if (frame?.Get(part)?.Pixels is { } drawn)
        {
            // What a frame draws anew is where it is drawn.
            (pixels, by) = (drawn, Vector2i.Zero);
        }
        else if (loops != null)
        {
            foreach (var (step, stepMoves) in loops)
            {
                if (step.Get(part)?.Pixels is { } looped)
                    pixels = looped;
                else
                    by += stepMoves[part][facing];
            }
        }

        for (var y = Math.Max(0, by.Y); y < rig.Canvas && y - by.Y < rig.Canvas; y++)
        {
            for (var x = Math.Max(0, by.X); x < rig.Canvas && x - by.X < rig.Canvas; x++)
            {
                var alpha = pixels[BodyRigRules.PixelIndex(rig.Canvas, facing, x - by.X, y - by.Y) + 3];
                var under = canvas[y * rig.Canvas + x] * (byte.MaxValue - alpha) / byte.MaxValue;
                canvas[y * rig.Canvas + x] = (byte) (mark ? alpha + under : under);
            }
        }
    }

    private static bool[] Everything(BodyRigData rig)
    {
        var all = new bool[rig.Parts.Count];
        Array.Fill(all, true);
        return all;
    }

    /// <summary>How much parts hide of a point of an item, in pixels from the middle of its sprite.</summary>
    public static byte CoverAt(BodyRigData rig, byte[] cover, BodyRigPlace place, Vector2 point)
    {
        var at = (Middle(rig) + place.Put(point) + (Vector2) place.Move).Floored();
        return at.X >= 0 && at.Y >= 0 && at.X < rig.Canvas && at.Y < rig.Canvas ? cover[at.Y * rig.Canvas + at.X] : (byte) 0;
    }

    /// <summary>
    /// Whether an item may go under those parts: one that can be a weapon has to show enough of itself, and what shows through
    /// a glassy part counts for as much as is seen of it.
    /// </summary>
    public static bool MayGoUnder(BodyRigData rig, BodyRigAnchorSlot slot, byte[] cover, BodyRigPlace place, BodyRigItemArt? art)
    {
        if (!BodyRigRules.CanHoldWeapon(slot) && !BodyRigRules.IsPartAnchor(slot))
            return true;

        if (art == null || art.Points.Count == 0)
            return false;

        var seen = 0;
        foreach (var point in art.Points)
        {
            seen += byte.MaxValue - CoverAt(rig, cover, place, point);
        }

        return seen >= art.Points.Count * byte.MaxValue * MinSeen;
    }
}
