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

    /// <summary>The body stands again, or the part a loop plays on.</summary>
    Once,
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

    /// <summary>How long it shows, in milliseconds; while walking, at the speed a human runs.</summary>
    public int Time = DefaultTime;

    /// <summary>The parts that differ from how they stand; a part not listed moves along with its parent.</summary>
    public List<BodyRigFramePart> Parts = new();

    /// <summary>What it does to worn and held items besides moving them along with the parts they are on.</summary>
    public List<BodyRigAnchor> Anchors = new();

    public BodyRigAnchor? GetAnchor(BodyRigAnchorSlot slot, int part = -1)
    {
        return Anchors.Find(anchor => anchor.Slot == slot && anchor.Part == part);
    }

    /// <summary>The entry of an item, added if it has none.</summary>
    public BodyRigAnchor EnsureAnchor(BodyRigAnchorSlot slot, int part = -1)
    {
        if (GetAnchor(slot, part) is { } known)
            return known;

        var added = new BodyRigAnchor { Slot = slot, Part = part };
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

    /// <summary>Whether it changes nothing.</summary>
    public bool IsEmpty => Pixels == null && Array.TrueForAll(X, x => x == 0) && Array.TrueForAll(Y, y => y == 0);

    public BodyRigFramePart Clone()
    {
        return new BodyRigFramePart { Part = Part, X = (int[]) X.Clone(), Y = (int[]) Y.Clone(), Pixels = Pixels };
    }
}
