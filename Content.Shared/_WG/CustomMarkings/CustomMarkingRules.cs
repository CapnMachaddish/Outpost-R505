using System.Linq;
using System.Text;
using Content.Shared._WG.Underwear;

namespace Content.Shared._WG.CustomMarkings;

/// <summary>Sizes, limits and checks for custom markings, shared by the editor and the server.</summary>
public static class CustomMarkingRules
{
    /// <summary>Width and height of one facing, the size of a body sprite.</summary>
    public const int FrameSize = 32;

    /// <summary>South, north, east and west, in the order an RSI stores them.</summary>
    public const int Facings = 4;

    /// <summary>Width and height of the sheet holding the four facings, two to a row.</summary>
    public const int SheetSize = FrameSize * 2;

    /// <summary>Size of one frame's sheet as raw RGBA bytes, the form art is uploaded in.</summary>
    public const int PixelBytes = SheetSize * SheetSize * 4;

    /// <summary>Most frames a marking has, whatever the server setting says. One is a still marking.</summary>
    public const int MaxFrames = 32;

    /// <summary>The shortest a frame of an animated marking shows, in milliseconds: about one rendered frame.</summary>
    public const int MinFrameTime = 20;

    /// <summary>The longest a frame shows, in milliseconds.</summary>
    public const int MaxFrameTime = 10000;

    public const int DefaultFrameTime = 200;

    /// <summary>Size of an erase mask: a bit for each pixel of each facing.</summary>
    public const int EraseBytes = Facings * FrameSize * FrameSize / 8;

    /// <summary>The canvas of art drawn for a 64 pixel custom body.</summary>
    public const int LargeFrameSize = 64;

    /// <summary>Whether art may have a canvas of this size: 32, or 64 for a 64 pixel custom body.</summary>
    public static bool IsValidCanvas(int size)
    {
        return size is FrameSize or LargeFrameSize;
    }

    /// <summary>As <see cref="SheetSize"/>, for a canvas size.</summary>
    public static int SheetSizeFor(int size)
    {
        return size * 2;
    }

    /// <summary>As <see cref="PixelBytes"/>, for a canvas size.</summary>
    public static int PixelBytesFor(int size)
    {
        return SheetSizeFor(size) * SheetSizeFor(size) * 4;
    }

    /// <summary>As <see cref="EraseBytes"/>, for a canvas size.</summary>
    public static int EraseBytesFor(int size)
    {
        return Facings * size * size / 8;
    }

    public const int HashLength = 64;

    public const int MaxNameLength = 32;

    /// <summary>Most custom markings a body can wear, underwear included, whatever the server setting says.</summary>
    public const int MaxWornCap = 16;

    /// <summary>Most hashes one art request may name.</summary>
    public const int MaxRequestedArt = 32;

    private const char WornSeparator = ',';
    private const char PlacementSeparator = ':';

    /// <summary>Whether <paramref name="hash"/> has the form of an art hash: lowercase hex of the right length.</summary>
    public static bool IsValidHash(string? hash)
    {
        if (hash is not { Length: HashLength })
            return false;

        foreach (var c in hash)
        {
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }

        return true;
    }

    /// <summary>Trims a library name, drops control characters and cuts it to length. May return an empty string.</summary>
    public static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var builder = new StringBuilder(MaxNameLength);
        foreach (var c in name.Trim())
        {
            if (char.IsControl(c))
                continue;

            builder.Append(c);
            if (builder.Length >= MaxNameLength)
                break;
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// How many markings worn at these placements count towards the limit. The first in each underwear slot is free;
    /// another in the same slot counts like any other marking.
    /// </summary>
    public static int CountWorn(IEnumerable<CustomMarkingPlacement> worn)
    {
        var count = 0;
        var free = UnderwearSlot.None;
        foreach (var placement in worn)
        {
            var slot = UnderwearSlots.Of(placement);
            if (slot == UnderwearSlot.None || (free & slot) != 0)
                count++;
            else
                free |= slot;
        }

        return count;
    }

    /// <summary>Whether one character may wear markings at all these placements.</summary>
    public static bool Fits(IEnumerable<CustomMarkingPlacement> worn, int max)
    {
        var all = worn.ToList();
        return all.Count == 0 || max > 0 && all.Count <= MaxWornCap && CountWorn(all) <= max;
    }

    /// <summary>Whether a marking can go on at a placement beside those already worn.</summary>
    public static bool HasRoom(IEnumerable<CustomMarkingPlacement> worn, CustomMarkingPlacement placement, int max)
    {
        return Fits(worn.Append(placement), max);
    }

    /// <summary>As the other overload, for a worn list.</summary>
    public static bool HasRoom(IEnumerable<CustomMarking> worn, CustomMarkingPlacement placement, int max)
    {
        return HasRoom(worn.Select(marking => marking.Placement), placement, max);
    }

    /// <summary>
    /// The usable part of a worn list: well-formed hashes and known placements, each pair once, as far as they fit
    /// <paramref name="max"/>. Order is kept, as later markings draw over earlier ones.
    /// </summary>
    public static List<CustomMarking> Clean(IEnumerable<CustomMarking>? worn, int max)
    {
        var clean = new List<CustomMarking>();
        if (worn == null)
            return clean;

        foreach (var crafted in worn)
        {
            if (clean.Count >= MaxWornCap)
                break;

            var marking = crafted;
            marking.Sides = CustomMarkingSides.Clean(marking.Placement, marking.Sides);
            if (IsValidHash(marking.Hash) && Enum.IsDefined(marking.Placement) && !clean.Contains(marking)
                && HasRoom(clean, marking.Placement, max))
                clean.Add(marking);
        }

        return clean;
    }

    /// <summary>
    /// Takes a marking off a worn list, or puts it on if there is room. Returns whether the list changed.
    /// </summary>
    public static bool Toggle(List<CustomMarking> worn, CustomMarking marking, int max)
    {
        if (worn.Remove(marking))
            return true;

        if (!HasRoom(worn, marking.Placement, max))
            return false;

        worn.Add(marking);
        return true;
    }

    /// <summary>
    /// Brings a worn list up to date with a library entry that was just saved: a changed entry the character
    /// wears is swapped for its new form in place, and a new entry is put on if there is room. One moved off an
    /// underwear slot comes off if it no longer fits. Returns whether the list changed.
    /// </summary>
    /// <param name="before">The entry as it was, or null when it is new.</param>
    public static bool ApplySaved(List<CustomMarking> worn, CustomMarkingEntry? before, CustomMarkingEntry saved, int max)
    {
        var marking = saved.ToWorn();
        if (before is not { } old)
        {
            if (worn.Contains(marking) || !HasRoom(worn, marking.Placement, max))
                return false;

            worn.Add(marking);
            return true;
        }

        var at = worn.IndexOf(old.ToWorn());
        if (at < 0 || worn[at] == marking)
            return false;

        worn.RemoveAt(at);
        if (!worn.Contains(marking) && HasRoom(worn, marking.Placement, max))
            worn.Insert(at, marking);

        return true;
    }

    /// <summary>Set on the last packed time when the animation plays back to the start instead of jumping to it.</summary>
    private const int PingPongBit = 0x8000;

    /// <summary>
    /// Frame times as stored beside art: two bytes for each frame, low byte first, with
    /// <paramref name="pingPong"/> as the top bit of the last. Null for a still marking, which has none worth keeping.
    /// </summary>
    public static byte[]? PackFrameTimes(int[] times, bool pingPong = false)
    {
        if (times.Length <= 1)
            return null;

        var packed = new byte[times.Length * 2];
        for (var i = 0; i < times.Length; i++)
        {
            var time = times[i] & ~PingPongBit;
            if (pingPong && i == times.Length - 1)
                time |= PingPongBit;

            packed[i * 2] = (byte) time;
            packed[i * 2 + 1] = (byte) (time >> 8);
        }

        return packed;
    }

    /// <summary>Reads <see cref="PackFrameTimes"/> bytes. Null when there are none, as for a still marking.</summary>
    public static int[]? UnpackFrameTimes(byte[]? packed)
    {
        if (packed == null || packed.Length < 4 || packed.Length % 2 != 0)
            return null;

        var times = new int[packed.Length / 2];
        for (var i = 0; i < times.Length; i++)
        {
            times[i] = (packed[i * 2] | packed[i * 2 + 1] << 8) & ~PingPongBit;
        }

        return times;
    }

    /// <summary>Whether <see cref="PackFrameTimes"/> bytes play back and forth.</summary>
    public static bool UnpackPingPong(byte[]? packed)
    {
        return UnpackFrameTimes(packed) != null && (packed![^1] << 8 & PingPongBit) != 0;
    }

    /// <summary>A worn list as the text saved with a character: <c>hash:placement</c> pairs, comma separated.</summary>
    public static string ToStored(IReadOnlyList<CustomMarking> worn)
    {
        var builder = new StringBuilder(worn.Count * (HashLength + 3));
        foreach (var marking in worn)
        {
            if (builder.Length > 0)
                builder.Append(WornSeparator);

            builder.Append(marking.Hash).Append(PlacementSeparator).Append(CustomMarkingSides.Pack(marking.Placement, marking.Sides));
        }

        return builder.ToString();
    }

    /// <summary>Reads <see cref="ToStored"/> text. Pairs it can't read are dropped.</summary>
    public static List<CustomMarking> FromStored(string? stored)
    {
        var worn = new List<CustomMarking>();
        if (string.IsNullOrEmpty(stored))
            return worn;

        foreach (var pair in stored.Split(WornSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var split = pair.IndexOf(PlacementSeparator);
            if (split < 0 || !int.TryParse(pair.AsSpan(split + 1), out var packed))
                continue;

            var (placement, sides) = CustomMarkingSides.Unpack(packed);
            worn.Add(new CustomMarking(pair[..split], placement, sides));
        }

        return Clean(worn, int.MaxValue);
    }
}
