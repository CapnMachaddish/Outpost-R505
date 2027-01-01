using System.Numerics;

namespace Content.Shared._WG.BodyRig;

/// <summary>What frames do to all that sits on a part: a turn clockwise about the canvas's corner, and then a move.</summary>
public readonly record struct BodyRigCarry(int Turn, Vector2 Move)
{
    /// <summary>What a frame does to what is on a part, with what it does to the parts that one is attached to.</summary>
    public static BodyRigCarry Of(BodyRigData rig, BodyRigFrame frame, int part, int facing)
    {
        var carry = default(BodyRigCarry);
        // Parts not validated yet may form a loop.
        for (var steps = 0; part >= 0 && part < rig.Parts.Count && steps <= rig.Parts.Count; steps++)
        {
            if (frame.Get(part) is { } changed)
            {
                var pivot = new Vector2(changed.PivotX[facing], changed.PivotY[facing]);
                var turn = changed.Turn[facing];
                carry = carry.Then(new BodyRigCarry(turn, BodyRigPose.Turned(-pivot, turn) + pivot + new Vector2(changed.X[facing], changed.Y[facing])));
            }

            part = rig.Parts[part].Parent;
        }

        return carry;
    }

    /// <summary>What frames do one after another, a loop's before that of a pose. Taken together, as each by itself would be rounded to whole pixels.</summary>
    public static BodyRigCarry Of(BodyRigData rig, IEnumerable<BodyRigFrame?> frames, int part, int facing)
    {
        var carry = default(BodyRigCarry);
        foreach (var frame in frames)
        {
            if (frame != null)
                carry = carry.Then(Of(rig, frame, part, facing));
        }

        return carry;
    }

    public BodyRigCarry Then(BodyRigCarry next)
    {
        return new BodyRigCarry(Turn + next.Turn, next.Put(Move));
    }

    /// <summary>Where a point of the canvas ends up.</summary>
    public Vector2 Put(Vector2 point)
    {
        return BodyRigPose.Turned(point, Turn) + Move;
    }
}
