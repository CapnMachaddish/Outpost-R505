using System.Numerics;

namespace Content.Shared._WG.BodyRig;

/// <summary>How an item sits on a body in one facing.</summary>
public struct BodyRigPlace
{
    /// <summary>Right and down of where a human wears it.</summary>
    public Vector2i Move;

    /// <summary>Degrees clockwise.</summary>
    public int Turn;

    public bool Hidden;

    /// <summary>Whether it is flipped left to right, before it is turned.</summary>
    public bool Flip;

    /// <summary>The facing whose art anatomy shows, plus one; 0 for the facing's own.</summary>
    public int View;

    /// <summary>How large it is drawn, in percent of its own size; 0 for as drawn.</summary>
    public int Scale;

    /// <summary>Where it is drawn among the parts, and the part it is drawn over or under.</summary>
    public BodyRigOrder Order;

    public int Beside;

    /// <summary>Whether its long side is level before it is turned.</summary>
    public BodyRigLevel Level;

    /// <summary>The box it goes in, if any, until <see cref="BodyRigFit.Settle"/> has put it there.</summary>
    public BodyRigBox Box;

    /// <summary>What its box multiplies its width and height by, instead of <see cref="Factor"/>; zero for nothing.</summary>
    public Vector2 Stretch;

    /// <summary>The side of its art that is seen in a facing.</summary>
    public int Side(int facing)
    {
        return View > 0 ? View - 1 : facing;
    }

    /// <summary>What its size is multiplied by.</summary>
    public float Factor => Scale > 0 ? Scale / (float) BodyRigRules.FullScale : 1;

    /// <summary>What its width and height are multiplied by.</summary>
    public Vector2 Size => Stretch == Vector2.Zero ? new Vector2(Factor, Factor) : Stretch;

    /// <summary>Puts what an anchor does to the item on top.</summary>
    public void Add(BodyRigAnchor? anchor, int facing)
    {
        if (anchor == null)
            return;

        Move += new Vector2i(anchor.X[facing], anchor.Y[facing]);
        Turn += anchor.Turn[facing];
        Hidden = HiddenBy(anchor, facing, Hidden);
        Flip ^= anchor.Flips[facing];
        if (anchor.View[facing] != 0)
            View = anchor.View[facing];

        if (anchor.IsScaled)
            Scale = anchor.Scale;

        if (anchor.Orders[facing] != BodyRigOrder.None)
            (Order, Beside) = (anchor.Orders[facing], anchor.Beside[facing]);

        if (anchor.Levels[facing] != BodyRigLevel.None)
            Level = anchor.Levels[facing];

        if (anchor.Boxes[facing].IsNoBox)
            Box = default;
        else if (anchor.Boxes[facing].IsSet)
            Box = anchor.Boxes[facing];
    }

    /// <summary>Has it go along with the part it is on.</summary>
    public void CarryBy(BodyRigData rig, BodyRigAnchorSlot slot, BodyRigCarry carry)
    {
        if (carry == default)
            return;

        var middle = BodyRigFit.Middle(rig);
        var to = carry.Put(middle + (Vector2) Move) - middle;
        Move = new Vector2i((int) MathF.Round(to.X), (int) MathF.Round(to.Y));
        if (carry.Turn == 0)
            return;

        Turn += carry.Turn;
        // A turn about a place far off can throw an item where nothing of the body goes.
        if (BodyRigRules.MustShow(slot))
            Move = BodyRigRules.Reach(rig, Move);
    }

    /// <summary>Whether an item is hidden once an anchor had its say, if it has any: the last one that does decides.</summary>
    private static bool HiddenBy(BodyRigAnchor anchor, int facing, bool hidden)
    {
        return !anchor.Shows[facing] && (hidden || anchor.Hides[facing]);
    }

    /// <summary>
    /// How an item sits in a facing with all that its anchors do to it, the standing body's first. One that must be seen
    /// is neither moved off nor hidden in every facing.
    /// </summary>
    /// <param name="all">
    /// For a kind that only weapons are: what the same place has for all items. A body can't hide weapons where it shows
    /// everything else, which would give nobody a sign of it.
    /// </param>
    public static BodyRigPlace Of(BodyRigData rig, BodyRigAnchorSlot slot, int facing, List<BodyRigAnchor?> anchors, List<BodyRigAnchor?>? all = null)
    {
        var place = new BodyRigPlace();
        foreach (var anchor in anchors)
        {
            place.Add(anchor, facing);
        }

        place.Hidden = Hides(facing);
        if (!BodyRigRules.MustShow(slot))
            return place;

        place.Move = BodyRigRules.Reach(rig, place.Move);
        if (!place.Hidden)
            return place;

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (!Hides(f))
                return place;
        }

        place.Hidden = false;
        return place;

        bool Hides(int f) => HiddenBetween(anchors, f) && (all == null || HiddenBetween(all, f));
    }

    /// <summary>Whether anchors hide what they are for in a facing between them.</summary>
    private static bool HiddenBetween(List<BodyRigAnchor?> anchors, int facing)
    {
        var hidden = false;
        foreach (var anchor in anchors)
        {
            hidden = anchor != null ? HiddenBy(anchor, facing, hidden) : hidden;
        }

        return hidden;
    }

    /// <summary>Where a point from the middle of the item's sprite ends up from there, before it is moved. Down is positive.</summary>
    public Vector2 Put(Vector2 point)
    {
        point *= Size;
        return BodyRigPose.Turned(Flip ? new Vector2(-point.X, point.Y) : point, Turn);
    }

    /// <summary>The point of the item's sprite that <see cref="Put"/> puts there.</summary>
    public Vector2 Find(Vector2 there)
    {
        var point = BodyRigPose.Turned(there, -Turn) / Size;
        return Flip ? new Vector2(-point.X, point.Y) : point;
    }
}

/// <summary>Puts a body in a frame of an animation.</summary>
public static class BodyRigPose
{
    /// <summary>How far each part is from where it stands in a frame, by part and facing: its own move and its parents'.</summary>
    public static Vector2i[][] Moves(BodyRigData rig, BodyRigFrame frame)
    {
        var moves = new Vector2i[rig.Parts.Count][];
        for (var i = 0; i < moves.Length; i++)
        {
            moves[i] = new Vector2i[BodyRigRules.Facings];
            var at = i;
            // Parts not validated yet may form a loop.
            for (var steps = 0; at >= 0 && at < moves.Length && steps <= moves.Length; steps++)
            {
                if (frame.Get(at) is { } changed)
                {
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        moves[i][f] += new Vector2i(changed.X[f], changed.Y[f]);
                    }
                }

                at = rig.Parts[at].Parent;
            }
        }

        return moves;
    }

    /// <summary>The body as it is in a frame, without its animations. What didn't change is shared with it.</summary>
    /// <param name="alike">A body that has some of the same parts, and what it is in the frame, to share those with.</param>
    public static BodyRigData Apply(BodyRigData rig, BodyRigFrame frame, (BodyRigData Rig, BodyRigData Posed)? alike = null)
    {
        var moves = Moves(rig, frame);
        var posed = new BodyRigData { Canvas = rig.Canvas, FrameX = rig.FrameX, FrameY = rig.FrameY, Anchors = rig.Anchors };
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            var part = rig.Parts[i];
            if (alike is { } other && ReferenceEquals(part, other.Rig.Parts[i]))
            {
                posed.Parts.Add(other.Posed.Parts[i]);
                continue;
            }

            var changed = frame.Get(i);
            if (changed?.Pixels is { } drawn)
                part = part.With(drawn);
            else if (!Array.TrueForAll(moves[i], move => move == Vector2i.Zero))
                part = part.With(Shift(part.Pixels, rig.Canvas, moves[i]));

            if (changed?.Cloth is { } cloth)
            {
                if (ReferenceEquals(part, rig.Parts[i]))
                    part = part.With(part.Pixels);

                part.Cloth = part.Cloth.With(cloth);
            }

            posed.Parts.Add(part);
        }

        return posed;
    }

    /// <summary>The part that what sits at an anchor moves with, or -1 for none.</summary>
    public static int Carrier(BodyRigData rig, BodyRigAnchorSlot slot, int part)
    {
        if (BodyRigRules.IsPartAnchor(slot))
            return part;

        if (BodyRigRules.IsUnderwear(slot))
            return rig.GetAnchor(slot)?.Part ?? BodyRigRules.GarmentPart(rig, slot);

        if (BodyRigRules.IsAnatomy(slot))
            return rig.GetAnchor(slot)?.Part ?? BodyRigAnatomy.DefaultPart(rig, slot);

        var head = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head);
        if (head >= 0 && slot is BodyRigAnchorSlot.Hair or BodyRigAnchorSlot.Head or BodyRigAnchorSlot.Eyes or BodyRigAnchorSlot.Mask or BodyRigAnchorSlot.Ears)
            return head;

        return rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
    }

    /// <summary>A point turned clockwise about the origin, with down positive.</summary>
    public static Vector2 Turned(Vector2 point, int degrees)
    {
        degrees = BodyRigAnchor.CleanTurn(degrees);
        // Right angles are exact, so that they keep the pixels.
        if (degrees % 90 == 0)
        {
            return (degrees / 90) switch
            {
                1 => new Vector2(-point.Y, point.X),
                2 => -point,
                3 => new Vector2(point.Y, -point.X),
                _ => point,
            };
        }

        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        return new Vector2(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos);
    }

    /// <summary>Moves each facing of a sheet by its own offset. What leaves the canvas is lost.</summary>
    public static byte[] Shift(byte[] pixels, int canvas, Vector2i[] by)
    {
        var shifted = new byte[pixels.Length];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var left = Math.Max(0, by[f].X);
            var width = canvas - Math.Abs(by[f].X);
            if (width <= 0)
                continue;

            for (var y = Math.Max(0, by[f].Y); y < canvas && y - by[f].Y < canvas; y++)
            {
                Array.Copy(
                    pixels,
                    BodyRigRules.PixelIndex(canvas, f, left - by[f].X, y - by[f].Y),
                    shifted,
                    BodyRigRules.PixelIndex(canvas, f, left, y),
                    width * 4);
            }
        }

        return shifted;
    }
}
