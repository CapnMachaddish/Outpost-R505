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

    /// <summary>What its size is multiplied by.</summary>
    public float Factor => Scale > 0 ? Scale / (float) BodyRigRules.FullScale : 1;

    /// <summary>Puts what an anchor does to the item on top.</summary>
    public void Add(BodyRigAnchor? anchor, int facing)
    {
        if (anchor == null)
            return;

        Move += new Vector2i(anchor.X[facing], anchor.Y[facing]);
        Turn += anchor.Turn[facing];
        Hidden |= anchor.Hides[facing];
        Flip ^= anchor.Flips[facing];
        if (anchor.View[facing] != 0)
            View = anchor.View[facing];

        if (anchor.IsScaled)
            Scale = anchor.Scale;
    }

    /// <summary>
    /// How an item sits in a facing with all that its anchors do to it, the standing body's first. One that must be seen
    /// is neither moved off nor hidden in every facing.
    /// </summary>
    public static BodyRigPlace Of(BodyRigData rig, BodyRigAnchorSlot slot, int facing, List<BodyRigAnchor?> anchors)
    {
        var place = new BodyRigPlace();
        foreach (var anchor in anchors)
        {
            place.Add(anchor, facing);
        }

        if (!BodyRigRules.MustShow(slot))
            return place;

        place.Move = BodyRigRules.Reach(rig, place.Move);
        place.Hidden = place.Hidden && !IsHidden(anchors);
        return place;
    }

    /// <summary>Whether anchors hide what they are for in every facing between them.</summary>
    private static bool IsHidden(List<BodyRigAnchor?> anchors)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (!anchors.Exists(anchor => anchor?.Hides[f] == true))
                return false;
        }

        return true;
    }

    /// <summary>Where a point from the middle of the item's sprite ends up from there, before it is moved. Down is positive.</summary>
    public Vector2 Put(Vector2 point)
    {
        point *= Factor;
        return BodyRigPose.Turned(Flip ? new Vector2(-point.X, point.Y) : point, Turn);
    }

    /// <summary>The point of the item's sprite that <see cref="Put"/> puts there.</summary>
    public Vector2 Find(Vector2 there)
    {
        var point = BodyRigPose.Turned(there, -Turn) / Factor;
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
    public static BodyRigData Apply(BodyRigData rig, BodyRigFrame frame)
    {
        var moves = Moves(rig, frame);
        var posed = new BodyRigData { Canvas = rig.Canvas, FrameX = rig.FrameX, FrameY = rig.FrameY, Anchors = rig.Anchors };
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            var part = rig.Parts[i];
            if (frame.Get(i)?.Pixels is { } drawn)
                part = part.With(drawn);
            else if (!Array.TrueForAll(moves[i], move => move == Vector2i.Zero))
                part = part.With(Shift(part.Pixels, rig.Canvas, moves[i]));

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
