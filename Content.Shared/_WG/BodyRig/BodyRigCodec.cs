using System.Buffers.Binary;
using System.IO;
using System.Text;
using Content.Shared._WG.MappingMode;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Shared._WG.BodyRig;

/// <summary>How a body's sheets are written.</summary>
public enum BodyRigForm : byte
{
    /// <summary>As they are. The hash is taken over this.</summary>
    Raw,

    /// <summary>As PNGs, which is how a body is stored and sent to clients.</summary>
    Png,

    /// <summary>Without what is fully transparent, which is how a client sends one to be saved: it takes no image decoder to read.</summary>
    Packed,
}

/// <summary>
/// A body as bytes: raw, which is what its hash is taken over, or with each part's sheet as a PNG, which is how it
/// is stored and sent, or packed. Only the server makes PNGs of what a player sends; clients decode what it sends.
/// </summary>
public static class BodyRigCodec
{
    // Not a u8 literal: the sandbox's verifier rejects the pointer it compiles to.
    private static readonly byte[] Magic = { (byte) 'W', (byte) 'G', (byte) 'B', (byte) 'R' };

    /// <summary>The first version, before abilities, skin colour and frames.</summary>
    private const byte FirstVersion = 1;

    /// <summary>The version that added those, with one worn human part for every slot.</summary>
    private const byte AbilityVersion = 2;

    /// <summary>The version that added gear mounts.</summary>
    private const byte MountVersion = 4;

    /// <summary>
    /// The version that added animations. Bodies without any are still written as <see cref="MountVersion"/>, so that
    /// their hashes stay what they were.
    /// </summary>
    private const byte AnimationVersion = 5;

    /// <summary>The version that added poses. Likewise only written for bodies with any.</summary>
    private const byte PoseVersion = 6;

    /// <summary>The version that added loops. Likewise only written for bodies with any.</summary>
    private const byte LoopVersion = 7;

    /// <summary>
    /// The version that added turned items, items hidden in some facings and what frames do to items. Likewise only
    /// written for bodies with any.
    /// </summary>
    private const byte TurnVersion = 8;

    /// <summary>The version that added anatomy and flipped items. Likewise only written for bodies with any.</summary>
    private const byte AnatomyVersion = 9;

    /// <summary>The version that added parts with a colour of their own. Likewise only written for bodies with any.</summary>
    private const byte ColourVersion = 10;

    /// <summary>The version that added items drawn larger or smaller. Likewise only written for bodies with any.</summary>
    private const byte ScaleVersion = 11;

    // WOLFGATE(RaceProtogen) START: the visor of a body
    /// <summary>The version that added a part that is a visor. Likewise only written for bodies with one.</summary>
    private const byte VisorVersion = 12;
    // WOLFGATE END

    /// <summary>
    /// The version that added walks of poses, the fitting of items (what a frame shows, their order, boxes and kinds),
    /// cloth from another side of a garment, and loops that wait or follow another. Likewise only written for bodies with any.
    /// </summary>
    private const byte FitVersion = 13;

    /// <summary>
    /// The version that added poses struck from others, strides and runs. Likewise only written for bodies with any. What can't read
    /// it takes nothing of it, as with any version it doesn't know.
    /// </summary>
    private const byte FlowVersion = 14;

    /// <summary>What a loop has where a walk has its pose, plus one: that it waits between plays.</summary>
    private const byte WaitMark = 1;

    /// <summary>And that it follows another. One that does neither has nothing there.</summary>
    private const byte FollowMark = 2;

    /// <summary>Which of a slot's anchors one is. Room for several of one organ: so far there is only the first.</summary>
    private const byte FirstAnchor = 0;

    /// <summary>The bit of a facing's side that says it is flipped. Those below are the view.</summary>
    private const int FlipBit = 8;

    /// <summary>The most anchors a frame can have: one for each slot, one for each kind of item, and each part's five.</summary>
    private const int MaxFrameAnchors = 28 + BodyRigRules.MaxPartsCap * 5;

    /// <summary>The size of an anchor as it is written.</summary>
    private const int AnchorBytes = 9 + BodyRigRules.Facings * 13;

    /// <summary>The most that is written of what a frame does to a part, besides its art.</summary>
    private const int FramePartBytes = 3 + BodyRigRules.Facings * 10;

    /// <summary>How the numbers an anchor's order is written with are made up: the order, and the part plus one.</summary>
    private const int OrderShift = 6;

    /// <summary>How a box's hold and stretch are written in one number, over 0 for no box.</summary>
    private const int StretchStep = 16;

    /// <summary>What stands there for <see cref="BodyRigBox.NoBox"/>.</summary>
    private const byte NoBoxMark = byte.MaxValue;

    /// <summary>How a part's cloth is: the side it is from, and the quarters it is turned.</summary>
    private const int ClothTurnShift = 4;

    /// <summary>The bit over those for cloth in shadow.</summary>
    private const int ClothDark = 1 << 6;

    /// <summary>The bits of a frame's part that say which slots have cloth of their own are over those for the facings it turns.</summary>
    private const int FrameClothShift = 4;

    /// <summary>How the ways an item's long side lies in each facing are written in one number.</summary>
    private const int LevelBits = 2;

    /// <summary>The size of each of the two counts a run of pixels is packed with.</summary>
    private const int CountBytes = 2;

    /// <summary>Frames of its own a part is stored with. Always one: animations keep their frames for themselves.</summary>
    private const int PartFrames = 1;

    /// <summary>Room a sheet and its fields may take beyond its raw size, as a PNG of noise does.</summary>
    private const int SheetRoom = 1024;

    /// <summary>The time a part's single frame is stored with, in milliseconds.</summary>
    private const ushort StillFrameTime = 0;

    /// <summary>Largest encoded body decoded: every part's sheet and every redrawn one raw, and room for their fields.</summary>
    public static readonly int MaxBytes = MostBytes(BodyRigCaps.Raised);

    /// <summary>The size of the largest encoded body within some caps, in any form.</summary>
    public static int MostBytes(BodyRigCaps caps)
    {
        return (BodyRigRules.MaxPartsCap + caps.Redrawn) * (BodyRigRules.SheetBytes(BodyRigRules.MaxCanvas) + SheetRoom)
               + (caps.TotalFrames + caps.LoopFrames) * (BodyRigRules.MaxPartsCap * FramePartBytes + MaxFrameAnchors * AnchorBytes)
               + 4096;
    }

    public static byte[] Encode(BodyRigData rig, bool png)
    {
        return Encode(rig, png ? BodyRigForm.Png : BodyRigForm.Raw);
    }

    public static byte[] Encode(BodyRigData rig, BodyRigForm form)
    {
        var stream = new MemoryStream();
        stream.Write(Magic);
        var version = Flows(rig) ? FlowVersion
            : IsFitted(rig) ? FitVersion
            : rig.Parts.Exists(part => part.Visor) ? VisorVersion // WOLFGATE(RaceProtogen)
            : rig.Anchors.Exists(anchor => anchor.IsScaled) ? ScaleVersion
            : BodyRigRules.Takes(rig, BodyRigTint.Custom) ? ColourVersion
            : HasAnatomy(rig) ? AnatomyVersion
            : Turns(rig) ? TurnVersion
            : rig.Count(BodyRigTrigger.Loop) > 0 ? LoopVersion
            : rig.Count(BodyRigTrigger.Pose) > 0 ? PoseVersion
            : rig.Animations.Count > 0 ? AnimationVersion
            : MountVersion;
        stream.WriteByte(version);
        stream.WriteByte((byte) form);
        stream.WriteByte((byte) rig.Canvas);
        stream.WriteByte((byte) rig.FrameX);
        stream.WriteByte((byte) rig.FrameY);
        stream.WriteByte((byte) rig.Parts.Count);
        foreach (var part in rig.Parts)
        {
            WriteText(stream, part.Name);
            stream.WriteByte((byte) part.Kind);
            stream.WriteByte((byte) part.Side);
            stream.WriteByte((byte) (part.Parent + 1));
            foreach (var wear in part.Wears)
            {
                stream.WriteByte((byte) wear);
            }

            stream.WriteByte((byte) part.Abilities);
            stream.WriteByte((byte) part.Tint);
            if (part.Tint == BodyRigTint.Custom)
            {
                stream.WriteByte((byte) (part.Colour >> 16));
                stream.WriteByte((byte) (part.Colour >> 8));
                stream.WriteByte((byte) part.Colour);
            }

            WriteText(stream, part.Mount);
            // WOLFGATE(RaceProtogen) START
            if (version >= VisorVersion)
                stream.WriteByte(part.Visor ? (byte) 1 : (byte) 0);
            // WOLFGATE END

            if (version >= FitVersion)
            {
                stream.WriteByte((byte) ClothSlots(part.Cloth));
                WriteCloth(stream, part.Cloth);
            }

            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                stream.WriteByte((byte) part.Depth[f]);
                stream.WriteByte((byte) part.Order[f]);
            }

            stream.WriteByte(PartFrames);
            WriteShort(stream, StillFrameTime);
            WriteSheet(stream, part.Pixels, rig.Canvas, form);
        }

        stream.WriteByte((byte) rig.Anchors.Count);
        foreach (var anchor in rig.Anchors)
        {
            WriteAnchor(stream, anchor, version);
        }

        if (version >= AnimationVersion)
            WriteAnimations(stream, rig, form, version);

        return stream.ToArray();
    }

    /// <summary>Whether a body has anything that only <see cref="FlowVersion"/> can hold.</summary>
    private static bool Flows(BodyRigData rig)
    {
        return rig.Animations.Exists(animation => animation.Trigger == BodyRigTrigger.Pose
            ? animation.From >= 0
            : animation.Trigger == BodyRigTrigger.Walk && (animation.Stride > 0 || animation.Gait != BodyRigGait.Walk));
    }

    /// <summary>Whether a body has anything that only <see cref="FitVersion"/> can hold.</summary>
    private static bool IsFitted(BodyRigData rig)
    {
        return rig.Anchors.Exists(anchor => anchor.IsFitted)
               || rig.Parts.Exists(part => !part.Cloth.IsEmpty)
               || rig.Animations.Exists(animation => IsPoseWalk(animation) || TimingOf(animation) != 0 || animation.Frames.Exists(IsFitted));
    }

    private static bool IsFitted(BodyRigFrame frame)
    {
        return frame.Anchors.Exists(anchor => anchor.IsFitted) || frame.Parts.Exists(part => part.IsFitted);
    }

    /// <summary>A bit for each slot with cloth of its own.</summary>
    private static int ClothSlots(BodyRigClothSides? cloth)
    {
        var bits = 0;
        for (var s = 0; cloth != null && s < BodyRigRules.WarpedSlots.Length; s++)
        {
            if (cloth.Has(s))
                bits |= 1 << s;
        }

        return bits;
    }

    private static void WriteCloth(MemoryStream stream, BodyRigClothSides? cloth)
    {
        for (var s = 0; cloth != null && s < BodyRigRules.WarpedSlots.Length; s++)
        {
            for (var f = 0; cloth.Has(s) && f < BodyRigRules.Facings; f++)
            {
                var at = BodyRigClothSides.Index(s, f);
                stream.WriteByte((byte) (cloth.From[at] | cloth.Turn[at] << ClothTurnShift | (cloth.Dark[at] ? ClothDark : 0)));
            }
        }
    }

    private static BodyRigClothSides ReadCloth(byte[] bytes, ref int at, int slots)
    {
        var cloth = new BodyRigClothSides();
        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            for (var f = 0; (slots & 1 << s) != 0 && f < BodyRigRules.Facings; f++)
            {
                var side = bytes[at++];
                cloth.Dark[BodyRigClothSides.Index(s, f)] = (side & ClothDark) != 0;
                cloth.Set(s, f, side & (1 << ClothTurnShift) - 1, (side & ~ClothDark) >> ClothTurnShift);
            }
        }

        return cloth;
    }

    private static void WriteFit(MemoryStream stream, BodyRigFramePart part)
    {
        var turned = 0;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (part.Turn[f] != 0)
                turned |= 1 << f;
        }

        stream.WriteByte((byte) (turned | ClothSlots(part.Cloth) << FrameClothShift));
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (part.Turn[f] == 0)
                continue;

            WriteShort(stream, BodyRigAnchor.CleanTurn(part.Turn[f]));
            stream.WriteByte((byte) part.PivotX[f]);
            stream.WriteByte((byte) part.PivotY[f]);
        }

        WriteCloth(stream, part.Cloth);
    }

    private static void ReadFit(byte[] bytes, ref int at, BodyRigFramePart part)
    {
        var fit = bytes[at++];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if ((fit & 1 << f) == 0)
                continue;

            part.Turn[f] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at, 2));
            at += 2;
            part.PivotX[f] = bytes[at++];
            part.PivotY[f] = bytes[at++];
        }

        if (fit >> FrameClothShift is var slots and > 0)
            part.Cloth = ReadCloth(bytes, ref at, slots);
    }

    private static byte TimingOf(BodyRigAnimation animation)
    {
        return animation.Trigger != BodyRigTrigger.Loop ? (byte) 0
            : animation.Follows >= 0 ? FollowMark
            : animation.LongestWait > 0 ? WaitMark
            : (byte) 0;
    }

    private static bool IsPoseWalk(BodyRigAnimation animation)
    {
        return animation.Trigger == BodyRigTrigger.Walk && animation.Pose >= 0;
    }

    /// <summary>Whether a body has anything that only <see cref="TurnVersion"/> can hold.</summary>
    private static bool Turns(BodyRigData rig)
    {
        return rig.Anchors.Exists(anchor => anchor.IsTurnedOrPartlyHidden)
               || rig.Animations.Exists(animation => animation.Frames.Exists(frame => frame.Anchors.Count > 0));
    }

    /// <summary>Whether a body has anything that only <see cref="AnatomyVersion"/> can hold.</summary>
    private static bool HasAnatomy(BodyRigData rig)
    {
        bool Needs(BodyRigAnchor anchor) => BodyRigRules.IsAnatomy(anchor.Slot) || anchor.IsFlippedOrViewed;

        return rig.Anchors.Exists(Needs)
               || rig.Animations.Exists(animation => animation.Frames.Exists(frame => frame.Anchors.Exists(Needs)));
    }

    private static void WriteAnchor(MemoryStream stream, BodyRigAnchor anchor, byte version)
    {
        stream.WriteByte((byte) anchor.Slot);
        stream.WriteByte((byte) (anchor.Part + 1));
        var hides = Bits(anchor.Hides);
        stream.WriteByte((byte) (version >= TurnVersion ? hides : Math.Min(hides, 1)));
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            stream.WriteByte(unchecked((byte) (sbyte) anchor.X[f]));
            stream.WriteByte(unchecked((byte) (sbyte) anchor.Y[f]));
            if (version < TurnVersion)
                continue;

            WriteShort(stream, BodyRigAnchor.CleanTurn(anchor.Turn[f]));
        }

        if (version < AnatomyVersion)
            return;

        stream.WriteByte(FirstAnchor);
        stream.WriteByte((byte) anchor.Draw);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            stream.WriteByte((byte) (anchor.View[f] | (anchor.Flips[f] ? FlipBit : 0)));
        }

        if (version >= ScaleVersion)
            stream.WriteByte((byte) Math.Clamp(anchor.Scale, 0, byte.MaxValue));

        if (version < FitVersion)
            return;

        stream.WriteByte((byte) Bits(anchor.Shows));
        var levels = 0;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            levels |= (int) anchor.Levels[f] << f * LevelBits;
        }

        stream.WriteByte((byte) levels);
        stream.WriteByte((byte) anchor.Kind);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            stream.WriteByte((byte) ((int) anchor.Orders[f] << OrderShift | anchor.Beside[f] + 1));
            var box = anchor.Boxes[f];
            if (!box.IsSet)
            {
                stream.WriteByte(box.IsNoBox ? NoBoxMark : (byte) 0);
                continue;
            }

            stream.WriteByte((byte) (1 + (int) box.Hold + (int) box.Stretch * StretchStep));

            stream.WriteByte((byte) box.Left);
            stream.WriteByte((byte) box.Top);
            stream.WriteByte((byte) box.Width);
            stream.WriteByte((byte) box.Height);
            if (!box.Splits)
                continue;

            stream.WriteByte((byte) (box.RootX + 1));
            stream.WriteByte((byte) (box.RootY + 1));
        }
    }

    /// <summary>A bit for each facing.</summary>
    private static int Bits(bool[] facings)
    {
        var bits = 0;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (facings[f])
                bits |= 1 << f;
        }

        return bits;
    }

    private static BodyRigAnchor ReadAnchor(byte[] bytes, ref int at, byte version)
    {
        var anchor = new BodyRigAnchor { Slot = (BodyRigAnchorSlot) bytes[at++], Part = bytes[at++] - 1 };
        var hides = bytes[at++];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            anchor.Hides[f] = version >= TurnVersion ? (hides & 1 << f) != 0 : hides == 1;
            anchor.X[f] = unchecked((sbyte) bytes[at++]);
            anchor.Y[f] = unchecked((sbyte) bytes[at++]);
            if (version < TurnVersion)
                continue;

            anchor.Turn[f] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at, 2));
            at += 2;
        }

        if (version < AnatomyVersion)
            return anchor;

        if (bytes[at++] != FirstAnchor)
            throw new ArgumentException("The body has several anchors of one kind.");

        anchor.Draw = (BodyRigDraw) bytes[at++];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var side = bytes[at++];
            anchor.View[f] = side & FlipBit - 1;
            anchor.Flips[f] = (side & FlipBit) != 0;
        }

        if (version >= ScaleVersion)
            anchor.Scale = bytes[at++];

        if (version < FitVersion)
            return anchor;

        var shows = bytes[at++];
        var levels = bytes[at++];
        anchor.Kind = (BodyRigItemKind) bytes[at++];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            anchor.Shows[f] = (shows & 1 << f) != 0;
            anchor.Levels[f] = (BodyRigLevel) (levels >> f * LevelBits & (1 << LevelBits) - 1);
            var order = bytes[at++];
            anchor.Orders[f] = (BodyRigOrder) (order >> OrderShift);
            anchor.Beside[f] = (order & (1 << OrderShift) - 1) - 1;
            var mark = bytes[at++];
            if (mark == NoBoxMark)
                anchor.Boxes[f] = BodyRigBox.NoBox;

            if (mark is 0 or NoBoxMark)
                continue;

            var box = mark - 1;

            anchor.Boxes[f] = new BodyRigBox(bytes[at++], bytes[at++], bytes[at++], bytes[at++],
                (BodyRigHold) (box % StretchStep), (BodyRigStretch) (box / StretchStep));
            if (anchor.Boxes[f].Splits)
                anchor.Boxes[f] = anchor.Boxes[f] with { RootX = bytes[at++] - 1, RootY = bytes[at++] - 1 };
        }

        return anchor;
    }

    private static void WriteAnimations(MemoryStream stream, BodyRigData rig, BodyRigForm form, byte version)
    {
        stream.WriteByte((byte) rig.Animations.Count);
        foreach (var animation in rig.Animations)
        {
            stream.WriteByte((byte) animation.Trigger);
            if (version >= PoseVersion)
            {
                WriteText(stream, animation.Name);
                stream.WriteByte((byte) animation.Play);
                stream.WriteByte(animation.Stays ? (byte) 1 : (byte) 0);
            }

            if (version >= LoopVersion)
            {
                stream.WriteByte((byte) (animation.Part + 1));
                stream.WriteByte((byte) animation.When);
            }

            if (version >= FitVersion)
            {
                stream.WriteByte(IsPoseWalk(animation) ? (byte) (animation.Pose + 1) : TimingOf(animation));
                switch (TimingOf(animation))
                {
                    case WaitMark:
                        WriteWait(stream, animation.ShortestWait);
                        WriteWait(stream, animation.LongestWait);
                        break;
                    case FollowMark:
                        stream.WriteByte((byte) animation.Follows);
                        break;
                }
            }

            if (version >= FlowVersion && animation.Trigger == BodyRigTrigger.Pose)
            {
                stream.WriteByte((byte) (animation.From + 1));
            }
            else if (version >= FlowVersion && animation.Trigger == BodyRigTrigger.Walk)
            {
                stream.WriteByte((byte) animation.Gait);
                stream.WriteByte((byte) animation.Stride);
            }

            stream.WriteByte((byte) animation.Frames.Count);
            foreach (var frame in animation.Frames)
            {
                WriteShort(stream, frame.Time);
                stream.WriteByte((byte) frame.Parts.Count);
                foreach (var part in frame.Parts)
                {
                    stream.WriteByte((byte) part.Part);
                    stream.WriteByte(part.Pixels != null ? (byte) 1 : (byte) 0);
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        stream.WriteByte(unchecked((byte) (sbyte) part.X[f]));
                        stream.WriteByte(unchecked((byte) (sbyte) part.Y[f]));
                    }

                    if (version >= FitVersion)
                        WriteFit(stream, part);

                    if (part.Pixels != null)
                        WriteSheet(stream, part.Pixels, rig.Canvas, form);
                }

                if (version < TurnVersion)
                    continue;

                stream.WriteByte((byte) frame.Anchors.Count);
                foreach (var anchor in frame.Anchors)
                {
                    WriteAnchor(stream, anchor, version);
                }
            }
        }
    }

    /// <summary>
    /// An image's RGBA bytes, row by row. The sandbox gives shared code no way to read pixels, so the client reads
    /// them through its pixel span and the server and tests by index.
    /// </summary>
    public delegate byte[] PixelReader(Image<Rgba32> image);

    /// <summary>A body from <see cref="Encode"/>'s bytes, or null when they aren't well formed. Not validated.</summary>
    /// <param name="unfinished">
    /// Whether it may have more new art than a body can be saved with, as one still worked on does. Only for what this
    /// client wrote itself: its size isn't checked either.
    /// </param>
    /// <param name="caps">The animation it may have at most; by default the most that any account may.</param>
    public static BodyRigData? Decode(byte[]? bytes, PixelReader read, bool unfinished = false, BodyRigCaps? caps = null)
    {
        return Read(bytes, read, unfinished, caps ?? BodyRigCaps.Raised, out _);
    }

    /// <summary>
    /// A body from the bytes a client packed it in, or null when they aren't well formed or it has more than the caps
    /// allow, which is found before more than that is read. Not validated otherwise.
    /// </summary>
    /// <param name="error">The Fluent id of what is wrong.</param>
    public static BodyRigData? Unpack(byte[]? bytes, BodyRigCaps caps, out string? error)
    {
        error = "wg-body-rig-error-invalid";
        if (bytes == null || bytes.Length < 11 || bytes[Magic.Length + 1] != (byte) BodyRigForm.Packed)
            return null;

        if (bytes.Length > MostBytes(caps))
        {
            error = "wg-body-rig-error-size";
            return null;
        }

        var rig = Read(bytes, null, false, caps, out var over);
        error = rig != null ? null : over ?? error;
        return rig;
    }

    /// <param name="read">Null for bytes that may not hold PNGs.</param>
    /// <param name="over">The Fluent id of the cap it is over, if that is what is wrong.</param>
    private static BodyRigData? Read(byte[]? bytes, PixelReader? read, bool unfinished, BodyRigCaps caps, out string? over)
    {
        over = null;
        if (bytes == null || bytes.Length < 11 || bytes.Length > MostBytes(caps) && !unfinished)
            return null;

        try
        {
            var at = 0;
            for (var i = 0; i < Magic.Length; i++)
            {
                if (bytes[at++] != Magic[i])
                    return null;
            }

            var version = bytes[at++];
            if (version is < FirstVersion or > FlowVersion)
                return null;

            var form = (BodyRigForm) bytes[at++];
            var rig = new BodyRigData { Canvas = bytes[at++], FrameX = bytes[at++], FrameY = bytes[at++] };
            if (rig.Canvas != BodyRigRules.FrameSize && rig.Canvas != BodyRigRules.MaxCanvas)
                return null;

            var parts = bytes[at++];
            if (parts > BodyRigRules.MaxPartsCap)
                return null;

            for (var i = 0; i < parts; i++)
            {
                var part = new BodyRigPart();
                part.Name = ReadText(bytes, ref at);
                part.Kind = (BodyRigKind) bytes[at++];
                part.Side = (BodyRigSide) bytes[at++];
                part.Parent = bytes[at++] - 1;
                if (version > AbilityVersion)
                {
                    for (var s = 0; s < part.Wears.Length; s++)
                    {
                        part.Wears[s] = (BodyRigWear) bytes[at++];
                    }
                }
                else
                {
                    part.WearAll((BodyRigWear) bytes[at++]);
                }

                if (version >= AbilityVersion)
                {
                    part.Abilities = (BodyRigAbility) bytes[at++];
                    part.Tint = (BodyRigTint) bytes[at++];
                    if (part.Tint == BodyRigTint.Custom)
                    {
                        if (version < ColourVersion)
                            return null;

                        part.Colour = bytes[at++] << 16 | bytes[at++] << 8 | bytes[at++];
                    }
                }

                if (version >= MountVersion)
                    part.Mount = ReadText(bytes, ref at);

                // WOLFGATE(RaceProtogen) START
                if (version >= VisorVersion)
                {
                    var visor = bytes[at++];
                    if (visor > 1)
                        return null;

                    part.Visor = visor == 1;
                }
                // WOLFGATE END

                if (version >= FitVersion)
                {
                    var slots = bytes[at++];
                    if (slots >> BodyRigRules.WarpedSlots.Length != 0)
                        return null;

                    part.Cloth = ReadCloth(bytes, ref at, slots);
                }

                for (var f = 0; f < BodyRigRules.Facings; f++)
                {
                    part.Depth[f] = (BodyRigDepth) bytes[at++];
                    part.Order[f] = bytes[at++];
                }

                if (version >= AbilityVersion)
                {
                    if (bytes[at++] != PartFrames)
                        return null;

                    // The time of its single frame.
                    at += 2;
                }

                if (ReadSheet(bytes, ref at, rig.Canvas, form, read) is not { } sheet)
                    return null;

                part.Pixels = sheet;
                rig.Parts.Add(part);
            }

            var anchors = bytes[at++];
            for (var i = 0; i < anchors; i++)
            {
                rig.Anchors.Add(ReadAnchor(bytes, ref at, version));
            }

            if (version >= AnimationVersion && !ReadAnimations(bytes, ref at, rig, form, version, read, unfinished, caps, out over))
                return null;

            return at == bytes.Length ? rig : null;
        }
        catch (IndexOutOfRangeException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static void WriteShort(MemoryStream stream, int value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort) value);
        stream.Write(bytes);
    }

    private static void WriteText(MemoryStream stream, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        stream.WriteByte((byte) bytes.Length);
        stream.Write(bytes);
    }

    private static string ReadText(byte[] bytes, ref int at)
    {
        int length = bytes[at++];
        var text = Encoding.UTF8.GetString(bytes, at, length);
        at += length;
        return text;
    }

    private static void WriteSheet(MemoryStream stream, byte[] pixels, int canvas, BodyRigForm form)
    {
        var data = form switch
        {
            BodyRigForm.Png => ToPng(pixels, canvas),
            BodyRigForm.Packed => Pack(pixels),
            _ => pixels,
        };
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
        stream.Write(length);
        stream.Write(data);
    }

    /// <summary>A sheet with its length in front, or null when it isn't one for the canvas.</summary>
    private static byte[]? ReadSheet(byte[] bytes, ref int at, int canvas, BodyRigForm form, PixelReader? read)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at, 4));
        at += 4;
        if (length < 0 || length > bytes.Length - at)
            return null;

        var data = bytes.AsSpan(at, length).ToArray();
        at += length;
        var sheet = form switch
        {
            BodyRigForm.Png => read == null ? null : FromPng(data, canvas, read),
            BodyRigForm.Packed => Spread(data, canvas),
            _ => data,
        };
        return sheet?.Length == BodyRigRules.SheetBytes(canvas) ? sheet : null;
    }

    /// <summary>A sheet as runs: how many pixels show nothing, how many do after them, and those.</summary>
    private static byte[] Pack(byte[] pixels)
    {
        var stream = new MemoryStream();
        for (var at = 0; at < pixels.Length;)
        {
            var shows = at;
            while (shows < pixels.Length && pixels[shows + 3] == 0)
            {
                shows += 4;
            }

            var ends = shows;
            while (ends < pixels.Length && pixels[ends + 3] != 0)
            {
                ends += 4;
            }

            WriteShort(stream, (shows - at) / 4);
            WriteShort(stream, (ends - shows) / 4);
            stream.Write(pixels.AsSpan(shows, ends - shows));
            at = ends;
        }

        return stream.ToArray();
    }

    /// <summary>The sheet that <see cref="Pack"/> made these runs of, or null when they are of no sheet for the canvas.</summary>
    private static byte[]? Spread(byte[] data, int canvas)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        var to = 0;
        for (var at = 0; at < data.Length;)
        {
            if (data.Length - at < CountBytes * 2)
                return null;

            to += BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at, CountBytes)) * 4;
            var length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + CountBytes, CountBytes)) * 4;
            at += CountBytes * 2;
            if (length > data.Length - at || length > sheet.Length - to)
                return null;

            Array.Copy(data, at, sheet, to, length);
            at += length;
            to += length;
        }

        return to == sheet.Length ? sheet : null;
    }

    private static bool ReadAnimations(
        byte[] bytes,
        ref int at,
        BodyRigData rig,
        BodyRigForm form,
        byte version,
        PixelReader? read,
        bool unfinished,
        BodyRigCaps caps,
        out string? over)
    {
        over = null;
        var redrawn = 0;
        var total = 0;
        var animations = bytes[at++];
        for (var i = 0; i < animations; i++)
        {
            var animation = new BodyRigAnimation { Trigger = (BodyRigTrigger) bytes[at++] };
            if (version >= PoseVersion)
            {
                animation.Name = ReadText(bytes, ref at);
                animation.Play = (BodyRigPlay) bytes[at++];
                animation.Stays = bytes[at++] == 1;
            }

            if (version >= LoopVersion)
            {
                animation.Part = bytes[at++] - 1;
                animation.When = (BodyRigWhen) bytes[at++];
            }

            if (version >= FitVersion && !ReadTiming(bytes, ref at, animation))
                return false;

            if (version >= FlowVersion && animation.Trigger == BodyRigTrigger.Pose)
                animation.From = bytes[at++] - 1;
            else if (version >= FlowVersion && animation.Trigger == BodyRigTrigger.Walk)
                (animation.Gait, animation.Stride) = ((BodyRigGait) bytes[at++], bytes[at++]);

            var frames = bytes[at++];
            total += frames;
            if (frames > caps.Frames)
                over = caps.Frames > 0 ? "wg-body-rig-error-frames" : "wg-body-rig-error-frames-off";
            else if (total > caps.TotalFrames + caps.LoopFrames)
                over = "wg-body-rig-error-total-frames";

            if (over != null)
                return false;

            for (var n = 0; n < frames; n++)
            {
                var frame = new BodyRigFrame { Time = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at, 2)) };
                at += 2;
                var parts = bytes[at++];
                for (var p = 0; p < parts; p++)
                {
                    var part = new BodyRigFramePart { Part = bytes[at++] };
                    var drawn = bytes[at++] == 1;
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        part.X[f] = unchecked((sbyte) bytes[at++]);
                        part.Y[f] = unchecked((sbyte) bytes[at++]);
                    }

                    if (version >= FitVersion)
                        ReadFit(bytes, ref at, part);

                    if (drawn)
                    {
                        if (++redrawn > caps.Redrawn && !unfinished)
                        {
                            over = "wg-body-rig-error-redrawn";
                            return false;
                        }

                        if (ReadSheet(bytes, ref at, rig.Canvas, form, read) is not { } sheet)
                            return false;

                        part.Pixels = sheet;
                    }

                    frame.Parts.Add(part);
                }

                var anchors = version >= TurnVersion ? bytes[at++] : 0;
                for (var a = 0; a < anchors; a++)
                {
                    frame.Anchors.Add(ReadAnchor(bytes, ref at, version));
                }

                animation.Frames.Add(frame);
            }

            rig.Animations.Add(animation);
        }

        // The poses come after their walks.
        var poses = rig.Count(BodyRigTrigger.Pose);
        // And a loop may follow one after it.
        var loops = rig.Count(BodyRigTrigger.Loop);
        return rig.Animations.TrueForAll(animation =>
            animation.Follows < loops && animation.From < poses && (animation.Pose < 0 || IsPoseWalk(animation) && animation.Pose < poses));
    }

    /// <summary>Reads the pose a walk is for, or how long a loop waits or which it follows. False when that isn't well formed.</summary>
    private static bool ReadTiming(byte[] bytes, ref int at, BodyRigAnimation animation)
    {
        var mark = bytes[at++];
        if (animation.Trigger != BodyRigTrigger.Loop)
        {
            animation.Pose = mark - 1;
            return true;
        }

        switch (mark)
        {
            case 0:
                return true;
            case WaitMark:
                animation.ShortestWait = ReadWait(bytes, ref at);
                animation.LongestWait = ReadWait(bytes, ref at);
                return animation.LongestWait is > 0 and <= BodyRigRules.MaxLoopWait && animation.ShortestWait <= animation.LongestWait;
            case FollowMark:
                animation.Follows = bytes[at++];
                return true;
            default:
                return false;
        }
    }

    /// <summary>Writes a wait in three bytes, as two hold little over a minute.</summary>
    private static void WriteWait(MemoryStream stream, int wait)
    {
        stream.WriteByte((byte) (wait >> 16));
        stream.WriteByte((byte) (wait >> 8));
        stream.WriteByte((byte) wait);
    }

    private static int ReadWait(byte[] bytes, ref int at)
    {
        return bytes[at++] << 16 | bytes[at++] << 8 | bytes[at++];
    }

    /// <summary>A sheet of RGBA bytes as a PNG.</summary>
    public static byte[] ToPng(byte[] pixels, int canvas)
    {
        return ToPng(pixels, canvas * 2, canvas * 2);
    }

    /// <summary>RGBA bytes as a PNG.</summary>
    public static byte[] ToPng(byte[] pixels, int width, int height)
    {
        using var image = new Image<Rgba32>(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                image[x, y] = new Rgba32(pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]);
            }
        }

        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    /// <summary>A sheet's RGBA bytes from a PNG of the right size, or null.</summary>
    public static byte[]? FromPng(byte[] png, int canvas, PixelReader read)
    {
        var size = canvas * 2;
        if (!HasSize(png, size, size))
            return null;

        try
        {
            using var image = Image.Load<Rgba32>(new MemoryStream(png, false));
            if (image.Width != size || image.Height != size)
                return null;

            return Tidy(read(image));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Takes the colour from fully transparent pixels, so equal art gives equal bytes.</summary>
    public static byte[] Tidy(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] == 0)
                pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
        }

        return pixels;
    }

    /// <summary>
    /// Whether these bytes are a PNG of this size, read before decoding so that no other size is allocated and no
    /// other format is decoded.
    /// </summary>
    public static bool HasSize(byte[] png, int width, int height)
    {
        return WGMappingPngHeader.TryReadSize(png, out var w, out var h) && w == width && h == height;
    }
}
