using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;

namespace Content.Client._WG.CharacterStudio;

/// <summary>
/// What is open in the studio as it is kept on the player's own disk, so that a crash or a lost connection doesn't
/// take it along.
/// </summary>
public sealed class StudioDraft
{
    private static readonly byte[] Magic = { (byte) 'W', (byte) 'G', (byte) 'S', (byte) 'D' };
    private const byte Version = 1;

    /// <summary>For a draft with a marking whose facings are placed apart, which holds those too.</summary>
    private const byte SidesVersion = 2;

    /// <summary>For a draft with something done on purpose, which says that and whether it has such a marking too.</summary>
    private const byte NotesVersion = 3;

    /// <summary>Most notes read, which is more than there are guesses to make.</summary>
    private const int MaxNotes = 1000;

    /// <summary>Most markings read, which is more than a character can wear.</summary>
    private const int MaxMarkings = 64;

    /// <summary>Largest draft read.</summary>
    public static readonly int MaxBytes = BodyRigCodec.MaxBytes + 64 * 1024 * 1024;

    /// <summary>Whose it is, and when it was kept.</summary>
    public string Character = string.Empty;

    public DateTime Time;

    /// <summary>The custom body, or null for the species' own.</summary>
    public BodyRigData? Body;

    public string BodyName = string.Empty;

    /// <summary>The library entry the body was opened from, or 0, what it was saved as and whether it still is that.</summary>
    public int BodyEntry;

    public string? BodyHash;
    public bool BodyChanged;

    /// <summary>The markings. An entry is as the library had it then.</summary>
    public List<StudioMarking> Markings = new();

    /// <summary>What the player did on purpose with the body, as <see cref="StudioDocument.WriteNotes"/> has it.</summary>
    public List<string> Notes = new();

    public static StudioDraft Of(StudioDocument doc, string character)
    {
        return new StudioDraft
        {
            Character = character,
            Time = DateTime.UtcNow,
            Body = doc.Body,
            BodyName = doc.BodyName,
            BodyEntry = doc.BodyEntry,
            BodyHash = doc.SourceHash,
            BodyChanged = doc.BodyChanged,
            Markings = new List<StudioMarking>(doc.Markings),
            Notes = doc.WriteNotes(false),
        };
    }

    public byte[] Encode()
    {
        var stream = new MemoryStream();
        // A draft without them stays readable to a build that doesn't know them.
        var sided = Markings.Exists(marking => marking.Sides != 0 || marking.Worn is { Sides: not 0 });
        stream.Write(Magic);
        stream.WriteByte(Notes.Count > 0 ? NotesVersion : sided ? SidesVersion : Version);
        if (Notes.Count > 0)
        {
            stream.WriteByte(sided ? (byte) 1 : (byte) 0);
            WriteInt(stream, Notes.Count);
            foreach (var note in Notes)
            {
                WriteText(stream, note);
            }
        }

        WriteText(stream, Character);
        WriteInt(stream, (int) (Time.Ticks >> 32));
        WriteInt(stream, unchecked((int) Time.Ticks));
        WriteBytes(stream, Body == null ? null : BodyRigCodec.Encode(Body, BodyRigCaps.Ordinary.IsExceededBy(Body) ? BodyRigForm.Packed : BodyRigForm.Raw));
        WriteText(stream, BodyName);
        WriteInt(stream, BodyEntry);
        WriteText(stream, BodyHash);
        stream.WriteByte(BodyChanged ? (byte) 1 : (byte) 0);
        WriteInt(stream, Markings.Count);
        foreach (var marking in Markings)
        {
            WriteText(stream, marking.Name);
            stream.WriteByte((byte) marking.Placement);
            WriteText(stream, marking.Hash);
            WriteInt(stream, marking.Entry?.Id ?? 0);
            WriteText(stream, marking.Entry?.Hash);
            WriteText(stream, marking.Worn?.Hash);
            stream.WriteByte((byte) (marking.Worn?.Placement ?? marking.Placement));
            if (sided)
            {
                WriteInt(stream, marking.Sides);
                WriteInt(stream, marking.Worn?.Sides ?? marking.Sides);
            }

            WriteBytes(stream, marking.Art?.Pixels);
            if (marking.Art is not { } art)
                continue;

            WriteInt(stream, art.Size);
            foreach (var time in art.GetFrameTimes())
            {
                WriteInt(stream, time);
            }

            WriteBytes(stream, art.Erase);
            WriteBytes(stream, art.Glow);
            stream.WriteByte(art.PingPong ? (byte) 1 : (byte) 0);
        }

        return stream.ToArray();
    }

    /// <summary>A draft from <see cref="Encode"/>'s bytes, or null when they aren't well formed or hold a body nothing could draw.</summary>
    public static StudioDraft? Decode(byte[] bytes)
    {
        try
        {
            var at = 0;
            foreach (var expected in Magic)
            {
                if (bytes[at++] != expected)
                    return null;
            }

            var version = bytes[at++];
            if (version is not (Version or SidesVersion or NotesVersion))
                return null;

            var draft = new StudioDraft();
            var sided = version == SidesVersion;
            if (version == NotesVersion)
            {
                sided = bytes[at++] == 1;
                var notes = ReadInt(bytes, ref at);
                if (notes is < 0 or > MaxNotes)
                    return null;

                for (var i = 0; i < notes; i++)
                {
                    draft.Notes.Add(ReadText(bytes, ref at) ?? string.Empty);
                }
            }

            draft.Character = ReadText(bytes, ref at) ?? string.Empty;
            var high = ReadInt(bytes, ref at);
            draft.Time = new DateTime((long) high << 32 | (uint) ReadInt(bytes, ref at), DateTimeKind.Utc);
            if (ReadBytes(bytes, ref at) is { } body)
            {
                draft.Body = BodyRigCodec.Decode(body, BodyRigPixels.Read, true);
                if (draft.Body == null)
                    return null;

                Mend(draft.Body);
                if (!Holds(draft.Body))
                    return null;
            }

            draft.BodyName = ReadText(bytes, ref at) ?? string.Empty;
            draft.BodyEntry = ReadInt(bytes, ref at);
            draft.BodyHash = ReadText(bytes, ref at);
            draft.BodyChanged = bytes[at++] == 1;
            var count = ReadInt(bytes, ref at);
            if (count is < 0 or > MaxMarkings)
                return null;

            for (var i = 0; i < count; i++)
            {
                if (ReadMarking(bytes, ref at, sided) is not { } marking)
                    return null;

                draft.Markings.Add(marking);
            }

            return at == bytes.Length ? draft : null;
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException)
        {
            return null;
        }
    }

    private static StudioMarking? ReadMarking(byte[] bytes, ref int at, bool sided)
    {
        var name = ReadText(bytes, ref at) ?? string.Empty;
        var placement = (CustomMarkingPlacement) bytes[at++];
        var hash = ReadText(bytes, ref at);
        var entry = ReadInt(bytes, ref at);
        var entryHash = ReadText(bytes, ref at);
        var wornHash = ReadText(bytes, ref at);
        var wornPlacement = (CustomMarkingPlacement) bytes[at++];
        if (!Enum.IsDefined(placement) || !Enum.IsDefined(wornPlacement))
            return null;

        var sides = sided ? CustomMarkingSides.Clean(placement, ReadInt(bytes, ref at)) : 0;
        var wornSides = sided ? CustomMarkingSides.Clean(wornPlacement, ReadInt(bytes, ref at)) : 0;

        CustomMarkingArt? art = null;
        if (ReadBytes(bytes, ref at) is { } pixels)
        {
            var size = ReadInt(bytes, ref at);
            if (!CustomMarkingRules.IsValidCanvas(size))
                return null;

            var frames = pixels.Length / CustomMarkingRules.PixelBytesFor(size);
            if (frames > CustomMarkingRules.MaxFrames)
                return null;

            var times = new int[frames];
            for (var i = 0; i < frames; i++)
            {
                times[i] = ReadInt(bytes, ref at);
            }

            var erase = ReadBytes(bytes, ref at);
            var glow = ReadBytes(bytes, ref at);
            art = CustomMarkingArt.FromPixels(pixels, times, erase, pingPong: bytes[at++] == 1, glow: glow, size: size);
            if (art == null)
                return null;
        }

        return new StudioMarking
        {
            Name = name,
            Placement = placement,
            Sides = sides,
            Hash = hash,
            Entry = entry == 0 ? null : new CustomMarkingEntry(entry, name, entryHash ?? string.Empty, placement, Sides: sides),
            Worn = wornHash == null ? null : new CustomMarking(wornHash, wornPlacement, wornSides),
            Art = art,
        };
    }

    /// <summary>Puts right where items go off the canvas, and drops what says nothing that could be: that is no reason to lose the rest.</summary>
    private static void Mend(BodyRigData body)
    {
        var lists = body.Animations.SelectMany(animation => animation.Frames).Select(frame => frame.Anchors).Append(body.Anchors);
        foreach (var anchors in lists)
        {
            anchors.ForEach(anchor => anchor.Clamp(body.Canvas));
            anchors.RemoveAll(anchor => !Holds(body, anchor));
        }
    }

    /// <summary>Whether the studio can work on a body: unfinished is fine, out of bounds isn't.</summary>
    private static bool Holds(BodyRigData body)
    {
        // Anchors are checked last, so a fault that is allowed here would let any through.
        if (body.Anchors.Exists(anchor => !Holds(body, anchor)))
            return false;

        if (body.Animations.Exists(animation => animation.Frames.Exists(frame => frame.Anchors.Exists(anchor => !Holds(body, anchor)))))
            return false;

        // How much new art there is is checked last too.
        if (BodyRigRules.CheckAnimations(StudioDocument.Copy(body), BodyRigCaps.Raised) is not (null or "wg-body-rig-error-redrawn"))
            return false;

        var fault = BodyRigRules.Validate(StudioDocument.Copy(body), BodyRigRules.Limits.Widest);
        return body.Parts.Count == 0 || fault is "wg-body-rig-error-torso" or "wg-body-rig-error-head"
            or "wg-body-rig-error-segments" or "wg-body-rig-error-mounts"
            or "wg-body-rig-error-redrawn" or "wg-body-rig-error-loop-sheets" || BodyRigRules.IsDrawable(fault);
    }

    private static bool Holds(BodyRigData body, BodyRigAnchor anchor)
    {
        if (!Enum.IsDefined(anchor.Slot) || !Enum.IsDefined(anchor.Draw)
            || Array.Exists(anchor.View, view => view is < 0 or > BodyRigRules.Facings)
            || !BodyRigRules.IsScale(anchor.Slot, anchor.Scale)
            || !BodyRigRules.IsFitting(body, anchor, true))
            return false;

        if ((BodyRigRules.IsAnatomy(anchor.Slot) || BodyRigRules.IsUnderwear(anchor.Slot)) && anchor.Part >= body.Parts.Count)
            return false;

        if (BodyRigRules.IsPartAnchor(anchor.Slot) && (anchor.Part < 0 || anchor.Part >= body.Parts.Count))
            return false;

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (anchor.X[f] < -body.Canvas || anchor.X[f] > body.Canvas || anchor.Y[f] < -body.Canvas || anchor.Y[f] > body.Canvas)
                return false;
        }

        return true;
    }

    private static void WriteInt(MemoryStream stream, int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    /// <summary>Writes bytes with their length in front, -1 for null.</summary>
    private static void WriteBytes(MemoryStream stream, byte[]? bytes)
    {
        WriteInt(stream, bytes?.Length ?? -1);
        if (bytes != null)
            stream.Write(bytes);
    }

    private static void WriteText(MemoryStream stream, string? text)
    {
        WriteBytes(stream, text == null ? null : Encoding.UTF8.GetBytes(text));
    }

    private static int ReadInt(byte[] bytes, ref int at)
    {
        if (bytes.Length - at < 4)
            throw new ArgumentException("The draft is cut short.");

        at += 4;
        return BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at - 4, 4));
    }

    private static byte[]? ReadBytes(byte[] bytes, ref int at)
    {
        var length = ReadInt(bytes, ref at);
        if (length < 0)
            return null;

        if (length > bytes.Length - at)
            throw new ArgumentException("The draft is cut short.");

        at += length;
        return bytes.AsSpan(at - length, length).ToArray();
    }

    private static string? ReadText(byte[] bytes, ref int at)
    {
        return ReadBytes(bytes, ref at) is { } text ? Encoding.UTF8.GetString(text) : null;
    }
}
