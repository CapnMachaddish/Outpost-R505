using System.Buffers.Binary;
using System.IO;
using System.Text;
using Content.Shared._WG.MappingMode;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// A body as bytes: raw, which is what its hash is taken over, or with each part's sheet as a PNG, which is how it
/// is stored and sent. Only the server encodes what a player sends; clients decode what the server sends.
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

    /// <summary>Which of a slot's anchors one is. Room for several of one organ: so far there is only the first.</summary>
    private const byte FirstAnchor = 0;

    /// <summary>The bit of a facing's side that says it is flipped. Those below are the view.</summary>
    private const int FlipBit = 8;

    /// <summary>The most anchors a frame can have: one for each slot, and each part's two.</summary>
    private const int MaxFrameAnchors = 16 + BodyRigRules.MaxPartsCap * 2;

    /// <summary>The size of an anchor as it is written.</summary>
    private const int AnchorBytes = 6 + BodyRigRules.Facings * 5;

    /// <summary>Frames of its own a part is stored with. Always one: animations keep their frames for themselves.</summary>
    private const int PartFrames = 1;

    /// <summary>Room a sheet and its fields may take beyond its raw size, as a PNG of noise does.</summary>
    private const int SheetRoom = 1024;

    /// <summary>The time a part's single frame is stored with, in milliseconds.</summary>
    private const ushort StillFrameTime = 0;

    /// <summary>Largest encoded body decoded: every part's sheet and every redrawn one raw, and room for their fields.</summary>
    public static readonly int MaxBytes = BodyRigRules.MaxPartsCap * (BodyRigRules.SheetBytes(BodyRigRules.MaxCanvas) + SheetRoom)
                                          + BodyRigRules.MaxRedrawn * (BodyRigRules.SheetBytes(BodyRigRules.MaxCanvas) + SheetRoom)
                                          + (BodyRigRules.MaxTotalFrames + BodyRigRules.MaxLoopFrames) * (BodyRigRules.MaxPartsCap * 16 + MaxFrameAnchors * AnchorBytes)
                                          + 4096;

    public static byte[] Encode(BodyRigData rig, bool png)
    {
        var stream = new MemoryStream();
        stream.Write(Magic);
        var version = rig.Parts.Exists(part => part.Visor) ? VisorVersion // WOLFGATE(RaceProtogen)
            : rig.Anchors.Exists(anchor => anchor.IsScaled) ? ScaleVersion
            : BodyRigRules.Takes(rig, BodyRigTint.Custom) ? ColourVersion
            : HasAnatomy(rig) ? AnatomyVersion
            : Turns(rig) ? TurnVersion
            : rig.Count(BodyRigTrigger.Loop) > 0 ? LoopVersion
            : rig.Count(BodyRigTrigger.Pose) > 0 ? PoseVersion
            : rig.Animations.Count > 0 ? AnimationVersion
            : MountVersion;
        stream.WriteByte(version);
        stream.WriteByte(png ? (byte) 1 : (byte) 0);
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

            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                stream.WriteByte((byte) part.Depth[f]);
                stream.WriteByte((byte) part.Order[f]);
            }

            stream.WriteByte(PartFrames);
            WriteShort(stream, StillFrameTime);
            WriteSheet(stream, part.Pixels, rig.Canvas, png);
        }

        stream.WriteByte((byte) rig.Anchors.Count);
        foreach (var anchor in rig.Anchors)
        {
            WriteAnchor(stream, anchor, version);
        }

        if (version >= AnimationVersion)
            WriteAnimations(stream, rig, png, version);

        return stream.ToArray();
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
        var hides = 0;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (anchor.Hides[f])
                hides |= 1 << f;
        }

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

        return anchor;
    }

    private static void WriteAnimations(MemoryStream stream, BodyRigData rig, bool png, byte version)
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

                    if (part.Pixels != null)
                        WriteSheet(stream, part.Pixels, rig.Canvas, png);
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
    public static BodyRigData? Decode(byte[]? bytes, PixelReader read, bool unfinished = false)
    {
        if (bytes == null || bytes.Length < 11 || bytes.Length > MaxBytes && !unfinished)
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
            if (version is < FirstVersion or > VisorVersion) // WOLFGATE(RaceProtogen): was ScaleVersion
                return null;

            var png = bytes[at++] == 1;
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

                if (ReadSheet(bytes, ref at, rig.Canvas, png, read) is not { } sheet)
                    return null;

                part.Pixels = sheet;
                rig.Parts.Add(part);
            }

            var anchors = bytes[at++];
            for (var i = 0; i < anchors; i++)
            {
                rig.Anchors.Add(ReadAnchor(bytes, ref at, version));
            }

            if (version >= AnimationVersion && !ReadAnimations(bytes, ref at, rig, png, version, read, unfinished))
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

    private static void WriteSheet(MemoryStream stream, byte[] pixels, int canvas, bool png)
    {
        var data = png ? ToPng(pixels, canvas) : pixels;
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
        stream.Write(length);
        stream.Write(data);
    }

    /// <summary>A sheet with its length in front, or null when it isn't one for the canvas.</summary>
    private static byte[]? ReadSheet(byte[] bytes, ref int at, int canvas, bool png, PixelReader read)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at, 4));
        at += 4;
        if (length < 0 || length > bytes.Length - at)
            return null;

        var data = bytes.AsSpan(at, length).ToArray();
        at += length;
        var sheet = png ? FromPng(data, canvas, read) : data;
        return sheet?.Length == BodyRigRules.SheetBytes(canvas) ? sheet : null;
    }

    private static bool ReadAnimations(byte[] bytes, ref int at, BodyRigData rig, bool png, byte version, PixelReader read, bool unfinished)
    {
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

            var frames = bytes[at++];
            total += frames;
            if (frames > BodyRigRules.MaxFramesCap || total > BodyRigRules.MaxTotalFrames + BodyRigRules.MaxLoopFrames)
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

                    if (drawn)
                    {
                        if (++redrawn > BodyRigRules.MaxRedrawn && !unfinished || ReadSheet(bytes, ref at, rig.Canvas, png, read) is not { } sheet)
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

        return true;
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
