using System.Linq;

namespace Content.Shared._WG.BodyRig;

/// <summary>A part that loops play on and all attached to it, which the sprite draws on layers of their own.</summary>
public sealed class BodyRigLooped
{
    public int Root;

    /// <summary>Whether each part of the body goes along with it.</summary>
    public bool[] Parts = Array.Empty<bool>();

    /// <summary>Its loops, each by its place among all of the body's and with the step its first frame is.</summary>
    public readonly List<(BodyRigAnimation Loop, int Number, int First)> Loops = new();

    /// <summary>The frames of all its loops, one loop after another. Step 0 is the part at rest; these follow.</summary>
    public readonly List<BodyRigFrame> Frames = new();

    /// <summary>How far each part is from where it rests, by frame, part and facing.</summary>
    public readonly List<Vector2i[][]> Moves = new();

    /// <summary>Whether any frame moves anything, rather than only drawing it anew.</summary>
    public bool Travels;

    public int Steps => Frames.Count + 1;

    /// <summary>Whether an animation of the whole body does more to the part than carry it along, so that the loops can't play in it.</summary>
    public bool IsChangedBy(BodyRigFrame frame)
    {
        return frame.Parts.Exists(part => Parts[part.Part] && (part.Part != Root || part.Pixels != null) && !part.IsEmpty);
    }
}

/// <summary>A run of parts that one layer draws, in each facing; every other one of a depth is a looping part's.</summary>
public sealed class BodyRigSlice
{
    public BodyRigDepth Depth;

    /// <summary>Its place at its depth, lowest first. Odd ones draw looping parts and the others draw the rest.</summary>
    public int Index;

    /// <summary>Per facing: what it draws, by place among the looping parts; -1 for parts at rest or nothing.</summary>
    public readonly int[] Owner = { -1, -1, -1, -1 };

    /// <summary>Per facing: the parts drawn, back to front.</summary>
    public readonly List<int>[] Parts = { new(), new(), new(), new() };

    /// <summary>Its sheet in each step of what it draws; only the first, at rest, for one that draws no looping part.</summary>
    public readonly List<byte[]> Sheets = new();
}

/// <summary>Which parts of a body loop, and how it is drawn so that they can.</summary>
public static class BodyRigLoops
{
    /// <summary>Whether a part is another one or hangs from it.</summary>
    public static bool IsUnder(BodyRigData rig, int part, int root)
    {
        // Parts not validated yet may form a ring.
        for (var steps = 0; part >= 0 && part < rig.Parts.Count && steps <= rig.Parts.Count; steps++)
        {
            if (part == root)
                return true;

            part = rig.Parts[part].Parent;
        }

        return false;
    }

    /// <summary>Whether an animation plays on the part an item is on: those that aren't loops play on all of them.</summary>
    public static bool Carries(BodyRigData rig, BodyRigAnimation animation, BodyRigAnchorSlot slot, int part)
    {
        return animation.Trigger != BodyRigTrigger.Loop
               || BodyRigPose.Carrier(rig, slot, part) is var carrier and >= 0 && IsUnder(rig, carrier, animation.Part);
    }

    /// <summary>Why loops can't play on a part, as a Fluent id, or null when they can.</summary>
    /// <param name="fault">The part in the way.</param>
    public static string? Fault(BodyRigData rig, int root, out int fault)
    {
        fault = root;
        if (root < 0 || root >= rig.Parts.Count)
            return "wg-body-rig-error-invalid";

        foreach (var animation in rig.Animations)
        {
            if (animation.Trigger != BodyRigTrigger.Loop || animation.Part == root)
                continue;

            if (IsUnder(rig, root, animation.Part) || IsUnder(rig, animation.Part, root))
                return "wg-body-rig-error-loop-nested";
        }

        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (!IsUnder(rig, i, root))
                continue;

            fault = i;
            if (rig.Parts[i].Kind == BodyRigKind.Torso)
                return "wg-body-rig-error-loop-torso";

            if (IsClothed(rig.Parts[i]))
                return "wg-body-rig-error-loop-clothing";
        }

        fault = -1;
        return null;
    }

    /// <summary>Whether clothing is fitted to a part, in any facing. It can't follow what the sprite animates by itself.</summary>
    private static bool IsClothed(BodyRigPart part)
    {
        if (Array.IndexOf(part.Depth, BodyRigDepth.Body) < 0)
            return false;

        for (var s = 0; s < part.Wears.Length; s++)
        {
            var wear = part.Wears[s];
            if ((BodyRigRules.IsHuman(wear) || wear == BodyRigWear.Wrap) && BodyRigRules.Covers(s, wear))
                return true;
        }

        return false;
    }

    /// <summary>The parts of a body that loop. Loops that can't play on theirs are left out.</summary>
    public static List<BodyRigLooped> Of(BodyRigData rig)
    {
        var found = new List<BodyRigLooped>();
        var number = -1;
        foreach (var animation in rig.Animations)
        {
            if (animation.Trigger != BodyRigTrigger.Loop)
                continue;

            number++;
            var looped = found.Find(known => known.Root == animation.Part);
            if (looped == null)
            {
                if (Fault(rig, animation.Part, out _) != null)
                    continue;

                looped = new BodyRigLooped { Root = animation.Part, Parts = new bool[rig.Parts.Count] };
                for (var i = 0; i < looped.Parts.Length; i++)
                {
                    looped.Parts[i] = IsUnder(rig, i, animation.Part);
                }

                found.Add(looped);
            }

            looped.Loops.Add((animation, number, looped.Steps));
            foreach (var frame in animation.Frames)
            {
                var moves = BodyRigPose.Moves(rig, frame);
                looped.Frames.Add(frame);
                looped.Moves.Add(moves);
                looped.Travels |= Array.Exists(moves, part => Array.Exists(part, move => move != Vector2i.Zero));
            }
        }

        return found;
    }

    /// <summary>Splits the showing parts into the runs the sprite's layers draw, the first of each depth among them.</summary>
    public static List<BodyRigSlice> Slices(BodyRigData rig, List<BodyRigLooped> looped, bool[] showing)
    {
        var slices = new List<BodyRigSlice>();
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            var runs = new List<BodyRigSlice>();
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                var run = 0;
                foreach (var part in BodyRigBaker.Ordered(rig, showing, f, depth))
                {
                    var owner = looped.FindIndex(loop => loop.Parts[part]);
                    if (owner < 0)
                        run += run % 2;
                    else if (run % 2 == 0)
                        run++;
                    else if (runs[run].Owner[f] != owner)
                        run += 2;

                    Grow(run);
                    runs[run].Owner[f] = owner;
                    runs[run].Parts[f].Add(part);
                }
            }

            Grow(0);
            slices.AddRange(runs);

            void Grow(int index)
            {
                while (runs.Count <= index)
                {
                    runs.Add(new BodyRigSlice { Depth = depth, Index = runs.Count });
                }
            }
        }

        return slices;
    }

    /// <summary>How many sheets the runs of parts over a body's composites take, over all the steps they show.</summary>
    public static int CountSheets(BodyRigData rig)
    {
        var looped = Of(rig);
        return Slices(rig, looped, BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig)))
            .Where(slice => slice.Index > 0)
            .Sum(slice => slice.Owner.Max(owner => owner < 0 ? 1 : looped[owner].Steps));
    }

    /// <summary>
    /// The body with only those pixels of its looping parts that show in every step, which is what can be counted on:
    /// clothing is cut around them, and a body needs enough of them.
    /// </summary>
    /// <param name="frame">The frame of another animation the body is in, if any.</param>
    public static BodyRigData Steady(BodyRigData rig, List<BodyRigLooped> looped, BodyRigFrame? frame = null)
    {
        var steady = rig;
        if (looped.Count > 0)
        {
            steady = new BodyRigData { Canvas = rig.Canvas, FrameX = rig.FrameX, FrameY = rig.FrameY, Anchors = rig.Anchors };
            steady.Parts.AddRange(rig.Parts);
        }

        foreach (var loop in looped)
        {
            foreach (var step in loop.Frames)
            {
                var moved = BodyRigPose.Apply(rig, step);
                for (var i = 0; i < rig.Parts.Count; i++)
                {
                    if (loop.Parts[i] && !ReferenceEquals(moved.Parts[i], rig.Parts[i]))
                        steady.Parts[i] = rig.Parts[i].With(Common(steady.Parts[i].Pixels, moved.Parts[i].Pixels));
                }
            }
        }

        if (frame == null)
            return steady;

        steady = BodyRigPose.Apply(steady, frame);
        var changed = looped.FindAll(loop => loop.IsChangedBy(frame));
        if (changed.Count == 0)
            return steady;

        // In these the loops don't play, so all of the part shows.
        var posed = BodyRigPose.Apply(rig, frame);
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (changed.Exists(loop => loop.Parts[i]))
                steady.Parts[i] = posed.Parts[i];
        }

        return steady;
    }

    /// <summary>A sheet with only the pixels that show in another too, each as faint as it is in the fainter of them.</summary>
    private static byte[] Common(byte[] pixels, byte[] other)
    {
        var common = (byte[]) pixels.Clone();
        for (var i = 0; i < common.Length; i += 4)
        {
            common[i + 3] = Math.Min(common[i + 3], other[i + 3]);
            if (common[i + 3] == 0)
                common[i] = common[i + 1] = common[i + 2] = 0;
        }

        return common;
    }
}
