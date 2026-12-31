using System.Linq;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>What plays an animation of a body.</summary>
[Serializable, NetSerializable]
public enum BodyRigTrigger : byte
{
    /// <summary>Walking and running.</summary>
    Walk,

    /// <summary>The player strikes it. A body may have several, each with a name.</summary>
    Pose,

    /// <summary>It plays on one part and all attached to it, whatever the rest of the body does. Several, with names too.</summary>
    Loop,

    /// <summary>Talking aloud, over and over while the body is heard saying something and doesn't walk.</summary>
    Talk,
}

/// <summary>When a loop plays.</summary>
[Serializable, NetSerializable]
public enum BodyRigWhen : byte
{
    Always,

    /// <summary>While the body goes nowhere.</summary>
    Standing,

    /// <summary>While it walks or runs.</summary>
    Moving,

    /// <summary>From when its player uses its action until they use it again.</summary>
    Button,
}

/// <summary>What a pose or a loop does after its last frame.</summary>
[Serializable, NetSerializable]
public enum BodyRigPlay : byte
{
    /// <summary>It starts over.</summary>
    Loop,

    /// <summary>It stays at its last frame.</summary>
    Hold,

    /// <summary>The body goes back to where it struck it from, or the part a loop plays on stands again.</summary>
    Once,
}

/// <summary>How fast a body goes for one of its walks to play. One without the other plays the one it has.</summary>
[Serializable, NetSerializable]
public enum BodyRigGait : byte
{
    Walk,
    Run,
}

/// <summary>Frames a body goes through while something happens to it.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigAnimation
{
    public BodyRigTrigger Trigger;

    /// <summary>What its player calls a pose or a loop.</summary>
    public string Name = "";

    /// <summary>What a pose or a loop does after its last frame. The walk starts over.</summary>
    public BodyRigPlay Play;

    /// <summary>The part a loop plays on; -1 for the other animations.</summary>
    public int Part = -1;

    /// <summary>When a loop plays.</summary>
    public BodyRigWhen When;

    /// <summary>Whether a pose is kept while the body moves or falls, in place of its walking animation.</summary>
    public bool Stays;

    /// <summary>
    /// The pose a walk is for, by its place among the body's poses, which must be one that <see cref="Stays"/>; -1 for the
    /// standing body's walk and all that isn't a walk.
    /// </summary>
    public int Pose = -1;

    /// <summary>How fast the body goes for a walk to play.</summary>
    public BodyRigGait Gait;

    /// <summary>How many pixels the body goes in one round of a walk, whose frames go by the distance then; 0 for one that goes by time.</summary>
    public int Stride;

    /// <summary>
    /// The pose a pose is struck from, by its place among the body's poses; -1 for the standing body. Its frames are the way in from
    /// there, and backwards the way out.
    /// </summary>
    public int From = -1;

    /// <summary>The least a loop that starts over waits before it plays again, in milliseconds. Each client picks a time between the two.</summary>
    public int ShortestWait;

    /// <summary>The most it waits, or 0 for one that plays without a break.</summary>
    public int LongestWait;

    /// <summary>The loop whose plays a loop starts with, by its place among the body's loops; -1 for one that keeps its own time.</summary>
    public int Follows = -1;

    public List<BodyRigFrame> Frames = new();

    /// <summary>How long all of its frames take, in milliseconds.</summary>
    public int Length => Frames.Sum(frame => frame.Time);

    /// <summary>The frame shown some milliseconds after it began, or -1 when the body stands again.</summary>
    public int FrameAt(double time)
    {
        var length = Length;
        if (length <= 0)
            return -1;

        if (time >= length)
        {
            if (Play == BodyRigPlay.Once)
                return -1;

            if (Play == BodyRigPlay.Hold)
                return Frames.Count - 1;

            time %= length;
        }

        for (var i = 0; i < Frames.Count; i++)
        {
            time -= Frames[i].Time;
            if (time < 0)
                return i;
        }

        return Frames.Count - 1;
    }

    public BodyRigAnimation Clone()
    {
        return new BodyRigAnimation
        {
            Trigger = Trigger,
            Name = Name,
            Play = Play,
            Stays = Stays,
            Pose = Pose,
            Gait = Gait,
            Stride = Stride,
            From = From,
            ShortestWait = ShortestWait,
            LongestWait = LongestWait,
            Follows = Follows,
            Part = Part,
            When = When,
            Frames = Frames.ConvertAll(frame => frame.Clone()),
        };
    }
}

/// <summary>One frame of an animation: the body as it stands, with some of its parts moved or drawn anew.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigFrame
{
    public const int DefaultTime = 120;

    /// <summary>How long it shows, in milliseconds; while walking, at the speed a human runs, or as its share of the stride.</summary>
    public int Time = DefaultTime;

    /// <summary>The parts that differ from how they stand; a part not listed moves along with its parent.</summary>
    public List<BodyRigFramePart> Parts = new();

    /// <summary>What it does to worn and held items besides moving them along with the parts they are on.</summary>
    public List<BodyRigAnchor> Anchors = new();

    public BodyRigAnchor? GetAnchor(BodyRigAnchorSlot slot, int part = -1, BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        return Anchors.Find(anchor => anchor.Slot == slot && anchor.Part == part && anchor.Kind == kind);
    }

    /// <summary>What it does to an item of a kind: what is for its kind alone, or else for all.</summary>
    public BodyRigAnchor? AnchorFor(BodyRigAnchorSlot slot, int part, BodyRigItemKind kind)
    {
        return (kind != BodyRigItemKind.Any ? GetAnchor(slot, part, kind) : null) ?? GetAnchor(slot, part);
    }

    /// <summary>The entry of an item, added if it has none.</summary>
    public BodyRigAnchor EnsureAnchor(BodyRigAnchorSlot slot, int part = -1, BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        if (GetAnchor(slot, part, kind) is { } known)
            return known;

        var added = new BodyRigAnchor { Slot = slot, Part = part, Kind = kind };
        Anchors.Add(added);
        return added;
    }

    public BodyRigFramePart? Get(int part)
    {
        return Parts.Find(changed => changed.Part == part);
    }

    /// <summary>The entry of a part, added if it has none.</summary>
    public BodyRigFramePart Ensure(int part)
    {
        if (Get(part) is { } known)
            return known;

        var added = new BodyRigFramePart { Part = part };
        Parts.Add(added);
        return added;
    }

    public BodyRigFrame Clone()
    {
        return new BodyRigFrame
        {
            Time = Time,
            Parts = Parts.ConvertAll(part => part.Clone()),
            Anchors = Anchors.ConvertAll(anchor => anchor.Clone()),
        };
    }
}

/// <summary>What a frame does to one part.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigFramePart
{
    public int Part;

    /// <summary>Right and down, per facing: how far the part, all attached to it and what they hold move.</summary>
    public int[] X = new int[BodyRigRules.Facings];

    public int[] Y = new int[BodyRigRules.Facings];

    /// <summary>
    /// The part's art in this frame, a sheet where it is drawn and not moved further; null for the art it stands in,
    /// moved. Never changed once made, so frames may share it.
    /// </summary>
    public byte[]? Pixels;

    /// <summary>
    /// Degrees clockwise, per facing, that all that sits on the part and on what is attached to it is turned: worn and held
    /// items, hair and the like. The parts themselves aren't turned, but may be drawn anew.
    /// </summary>
    public int[] Turn = new int[BodyRigRules.Facings];

    /// <summary>The corner of the canvas's pixels that is turned about, where that is on the standing body.</summary>
    public int[] PivotX = new int[BodyRigRules.Facings];

    public int[] PivotY = new int[BodyRigRules.Facings];

    /// <summary>The sides of garments the part takes its cloth from here, where that isn't as it stands; null for none. A loop has none.</summary>
    public BodyRigClothSides? Cloth;

    /// <summary>Whether it changes nothing.</summary>
    public bool IsEmpty => Pixels == null && Array.TrueForAll(X, x => x == 0) && Array.TrueForAll(Y, y => y == 0) && !IsFitted;

    /// <summary>Whether it does anything that only the last version can hold.</summary>
    public bool IsFitted => Array.Exists(Turn, turn => turn != 0) || Cloth is { IsEmpty: false };

    /// <summary>Flips it left to right, with east and west swapped, but for its art.</summary>
    /// <param name="axis">Twice how far from the left of the canvas the middle is that it is flipped about.</param>
    public void Mirror(int axis)
    {
        foreach (var facings in new[] { X, Y, Turn, PivotX, PivotY })
        {
            (facings[2], facings[3]) = (facings[3], facings[2]);
        }

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            X[f] = -X[f];
            if (Turn[f] == 0)
                continue;

            Turn[f] = BodyRigAnchor.CleanTurn(-Turn[f]);
            PivotX[f] = axis - PivotX[f];
        }

        Cloth?.Mirror();
    }

    public BodyRigFramePart Clone()
    {
        return new BodyRigFramePart
        {
            Part = Part,
            X = (int[]) X.Clone(),
            Y = (int[]) Y.Clone(),
            Pixels = Pixels,
            Turn = (int[]) Turn.Clone(),
            PivotX = (int[]) PivotX.Clone(),
            PivotY = (int[]) PivotY.Clone(),
            Cloth = Cloth?.Clone(),
        };
    }
}
