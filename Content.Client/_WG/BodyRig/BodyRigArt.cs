using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Content.Shared._WG.BodyRig;

namespace Content.Client._WG.BodyRig;

/// <summary>A state to draw out for a custom body.</summary>
/// <param name="Frames">Each a sheet of four facings, as RGBA bytes.</param>
/// <param name="Delays">How long each shows, in seconds; null for a state with one frame.</param>
public readonly record struct BodyRigState(string Name, IReadOnlyList<byte[]> Frames, IReadOnlyList<float>? Delays = null);

/// <summary>What a state shows in each facing, so that two can be told apart without keeping either.</summary>
public readonly record struct BodyRigPrint(ulong South, ulong North, ulong East, ulong West);

/// <summary>
/// States of an RSI as the one file the engine loads them from, which only has to be read and handed to the graphics card
/// then. All that takes long is done here, on any thread. A picture that is there several times, such as an empty facing,
/// is in the file once: <see cref="Corners"/> says where, as the file itself can't.
/// </summary>
public sealed class BodyRigArt
{
    /// <summary>The field of a packed RSI's PNG that its manifest is in (RsiLoading.RsicPngField).</summary>
    private const string ManifestField = "robusttoolbox_rsic_meta";

    /// <summary>The most bytes in a block of data that isn't compressed.</summary>
    private const int MostStored = ushort.MaxValue;

    private const uint AdlerBase = 65521;

    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    private static readonly uint[] Checks = MakeChecks();

    /// <summary>The file.</summary>
    public readonly byte[] Data;

    /// <summary>Where the picture of each frame is, by state, facing and frame.</summary>
    public readonly Dictionary<string, Vector2i[][]> Corners = new();

    /// <summary>What each of its states shows, for those with one frame.</summary>
    public readonly Dictionary<string, BodyRigPrint> Prints = new();

    /// <summary>What it takes up once it is loaded.</summary>
    public readonly long Bytes;

    /// <param name="canvas">Width and height of a facing.</param>
    /// <param name="srgb">False for data, such as displacement maps, that must reach the shader as stored.</param>
    public BodyRigArt(int canvas, IReadOnlyCollection<BodyRigState> states, bool srgb)
    {
        // The pictures that differ, by what they show, each with its place in the file.
        var pictures = new List<(byte[] Sheet, int Facing)>();
        var known = new Dictionary<ulong, List<int>>();
        var places = new Dictionary<string, int[][]>();
        foreach (var state in states)
        {
            var at = places[state.Name] = new int[BodyRigRules.Facings][];
            var prints = new ulong[BodyRigRules.Facings];
            for (var f = 0; f < at.Length; f++)
            {
                at[f] = new int[state.Frames.Count];
                for (var i = 0; i < state.Frames.Count; i++)
                {
                    prints[f] = PrintOf(state.Frames[i], canvas, f);
                    at[f][i] = PlaceOf(state.Frames[i], f, prints[f]);
                }
            }

            if (state.Frames.Count == 1)
                Prints[state.Name] = new BodyRigPrint(prints[0], prints[1], prints[2], prints[3]);
        }

        var across = Math.Max(1, (int) MathF.Ceiling(MathF.Sqrt(pictures.Count)));
        var down = Math.Max(1, (pictures.Count + across - 1) / across);
        foreach (var (state, at) in places)
        {
            Corners[state] = at.Select(frames => frames.Select(place => new Vector2i(place % across, place / across) * canvas).ToArray()).ToArray();
        }

        Bytes = (long) across * down * canvas * canvas * 4;
        Data = Pack(pictures, canvas, across, down, Manifest(canvas, states, srgb));

        int PlaceOf(byte[] sheet, int facing, ulong print)
        {
            if (!known.TryGetValue(print, out var alike))
                known[print] = alike = new List<int>();

            foreach (var place in alike)
            {
                if (Same(sheet, facing, pictures[place].Sheet, pictures[place].Facing, canvas))
                    return place;
            }

            alike.Add(pictures.Count);
            pictures.Add((sheet, facing));
            return pictures.Count - 1;
        }
    }

    /// <summary>What a sheet shows, by facing.</summary>
    public static BodyRigPrint PrintOf(byte[] sheet, int canvas)
    {
        return new BodyRigPrint(PrintOf(sheet, canvas, 0), PrintOf(sheet, canvas, 1), PrintOf(sheet, canvas, 2), PrintOf(sheet, canvas, 3));
    }

    /// <summary>What a facing of a sheet shows, as a number.</summary>
    private static ulong PrintOf(byte[] sheet, int canvas, int facing)
    {
        // Eight bytes at a time, each round spread over the whole number.
        var print = 14695981039346656037UL;
        for (var y = 0; y < canvas; y++)
        {
            var row = sheet.AsSpan(BodyRigRules.PixelIndex(canvas, facing, 0, y), canvas * 4);
            for (var x = 0; x + 8 <= row.Length; x += 8)
            {
                print = (print ^ BinaryPrimitives.ReadUInt64LittleEndian(row.Slice(x, 8))) * 0x9E3779B97F4A7C15UL;
                print ^= print >> 32;
            }
        }

        return print;
    }

    private static bool Same(byte[] one, int facing, byte[] other, int otherFacing, int canvas)
    {
        for (var y = 0; y < canvas; y++)
        {
            if (!one.AsSpan(BodyRigRules.PixelIndex(canvas, facing, 0, y), canvas * 4)
                    .SequenceEqual(other.AsSpan(BodyRigRules.PixelIndex(canvas, otherFacing, 0, y), canvas * 4)))
            {
                return false;
            }
        }

        return true;
    }

    private static string Manifest(int canvas, IReadOnlyCollection<BodyRigState> states, bool srgb)
    {
        var json = new StringBuilder();
        json.Append("{\"version\":1,\"license\":\"CC-BY-SA-3.0\",\"copyright\":\"Made by a player\",\"size\":{\"x\":")
            .Append(canvas).Append(",\"y\":").Append(canvas).Append('}');
        if (!srgb)
            json.Append(",\"load\":{\"srgb\":false}");

        json.Append(",\"states\":[");
        var first = true;
        foreach (var state in states)
        {
            json.Append(first ? "" : ",").Append("{\"name\":\"").Append(state.Name).Append("\",\"directions\":4");
            first = false;
            if (state.Delays is { } delays)
            {
                json.Append(",\"delays\":[");
                for (var f = 0; f < BodyRigRules.Facings; f++)
                {
                    json.Append(f > 0 ? ",[" : "[");
                    for (var i = 0; i < delays.Count; i++)
                    {
                        json.Append(i > 0 ? "," : "").Append(delays[i].ToString("0.###", CultureInfo.InvariantCulture));
                    }

                    json.Append(']');
                }

                json.Append(']');
            }

            json.Append('}');
        }

        return json.Append("]}").ToString();
    }

    /// <summary>
    /// The pictures side by side as a PNG that isn't compressed: it is gone again a moment later, and is read much faster.
    /// </summary>
    private static byte[] Pack(List<(byte[] Sheet, int Facing)> pictures, int canvas, int across, int down, string manifest)
    {
        // Each row begins with how it is filtered: not at all.
        var stride = across * canvas * 4 + 1;
        var rows = new byte[stride * down * canvas];
        for (var i = 0; i < pictures.Count; i++)
        {
            for (var y = 0; y < canvas; y++)
            {
                Array.Copy(pictures[i].Sheet, BodyRigRules.PixelIndex(canvas, pictures[i].Facing, 0, y),
                    rows, (i / across * canvas + y) * stride + 1 + i % across * canvas * 4, canvas * 4);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, across * canvas);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), down * canvas);
        // Eight bits a channel, RGBA.
        (header[8], header[9]) = (8, 6);

        var text = Encoding.UTF8.GetBytes($"{ManifestField}\0{manifest}");
        var stream = new MemoryStream(rows.Length + text.Length + 256);
        stream.Write(Signature, 0, Signature.Length);
        WriteChunk(stream, "IHDR", header);
        WriteChunk(stream, "tEXt", text);
        WriteChunk(stream, "IDAT", Store(rows));
        WriteChunk(stream, "IEND", Array.Empty<byte>());
        return stream.ToArray();
    }

    private static void WriteChunk(MemoryStream stream, string name, byte[] data)
    {
        var number = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number, 0, 4);
        var type = Encoding.UTF8.GetBytes(name);
        stream.Write(type, 0, 4);
        stream.Write(data, 0, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Check(Check(uint.MaxValue, type), data));
        stream.Write(number, 0, 4);
    }

    /// <summary>Bytes as a zlib stream of blocks that aren't compressed.</summary>
    private static byte[] Store(byte[] data)
    {
        var blocks = Math.Max(1, (data.Length + MostStored - 1) / MostStored);
        var stored = new byte[2 + blocks * 5 + data.Length + 4];
        (stored[0], stored[1]) = (0x78, 0x01);
        var to = 2;
        for (var from = 0; to == 2 || from < data.Length; from += MostStored)
        {
            var length = Math.Min(MostStored, data.Length - from);
            stored[to] = (byte) (from + length >= data.Length ? 1 : 0);
            BinaryPrimitives.WriteUInt16LittleEndian(stored.AsSpan(to + 1), (ushort) length);
            BinaryPrimitives.WriteUInt16LittleEndian(stored.AsSpan(to + 3), (ushort) ~length);
            Array.Copy(data, from, stored, to + 5, length);
            to += 5 + length;
        }

        uint a = 1, b = 0;
        for (var i = 0; i < data.Length; i++)
        {
            a += data[i];
            b += a;
            // The most that can be added before a sum leaves 32 bits is 5552.
            if (i % 5552 != 5551 && i != data.Length - 1)
                continue;

            a %= AdlerBase;
            b %= AdlerBase;
        }

        BinaryPrimitives.WriteUInt32BigEndian(stored.AsSpan(to), b << 16 | a);
        return stored;
    }

    private static uint Check(uint check, byte[] data)
    {
        foreach (var value in data)
        {
            check = Checks[(check ^ value) & 0xFF] ^ check >> 8;
        }

        return check;
    }

    /// <summary>The table of the checksum that ends each chunk of a PNG.</summary>
    private static uint[] MakeChecks()
    {
        var checks = new uint[256];
        for (var i = 0u; i < checks.Length; i++)
        {
            var check = i;
            for (var bit = 0; bit < 8; bit++)
            {
                check = (check & 1) != 0 ? 0xEDB88320 ^ check >> 1 : check >> 1;
            }

            checks[i] = check;
        }

        return checks;
    }
}
