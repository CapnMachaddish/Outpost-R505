using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Content.Shared._WG.PowderToy;

/// <summary>The limits a shared creation is held to, checked by the client before sending and by the server.</summary>
public static class PowderGalleryRules
{
    public const int MaxTitle = 40;
    public const int MaxDescription = 200;
    public const int MaxSearch = 40;

    /// <summary>One for each pixel of the screen.</summary>
    public const int MaxParticles = 612 * 384;

    /// <summary>Largest save. Drawings come to 2 to 120 KB; only a screen full of noise is over this.</summary>
    public const int MaxSaveBytes = 256 * 1024;

    public const int ThumbnailWidth = 153;
    public const int ThumbnailHeight = 96;

    /// <summary>Largest packed thumbnail: a little over one that doesn't compress at all.</summary>
    public const int MaxThumbnailBytes = ThumbnailWidth * ThumbnailHeight * 3 + 1024;

    /// <summary>Creations on one page of the gallery.</summary>
    public const int PageSize = 12;

    /// <summary>What every save starts with: a name and the format's version.</summary>
    public static readonly byte[] SaveHeader = { (byte) 'W', (byte) 'G', (byte) 'P', (byte) 'T', 1 };

    /// <summary>
    /// One line of plain text, cut to a length: no control or invisible characters, and no spaces at the ends or in rows.
    /// </summary>
    public static string Clean(string? text, int max)
    {
        var clean = new StringBuilder();
        foreach (var c in text ?? string.Empty)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                if (clean.Length > 0 && clean[clean.Length - 1] != ' ')
                    clean.Append(' ');
            }
            else if (char.GetUnicodeCategory(c) != UnicodeCategory.Format)
            {
                clean.Append(c);
            }
        }

        var line = clean.ToString();
        if (line.Length > max)
            line = line.Substring(0, char.IsHighSurrogate(line[max - 1]) ? max - 1 : max);

        return line.Trim();
    }

    public static bool IsSave(byte[]? save)
    {
        if (save == null || save.Length <= SaveHeader.Length || save.Length > MaxSaveBytes)
            return false;

        for (var i = 0; i < SaveHeader.Length; i++)
        {
            if (save[i] != SaveHeader[i])
                return false;
        }

        return true;
    }

    /// <summary>Packs a thumbnail's red, green and blue bytes.</summary>
    public static byte[] PackThumbnail(byte[] rgb)
    {
        var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, true))
        {
            deflate.Write(rgb, 0, rgb.Length);
        }

        return packed.ToArray();
    }

    /// <summary>A packed thumbnail's red, green and blue bytes, or null if it isn't exactly one thumbnail.</summary>
    public static byte[]? UnpackThumbnail(byte[]? packed)
    {
        if (packed == null || packed.Length == 0 || packed.Length > MaxThumbnailBytes)
            return null;

        try
        {
            // One byte more than a thumbnail, to notice when there is too much.
            var rgb = new byte[ThumbnailWidth * ThumbnailHeight * 3 + 1];
            var length = 0;
            using var deflate = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
            while (length < rgb.Length)
            {
                var read = deflate.Read(rgb, length, rgb.Length - length);
                if (read <= 0)
                    break;

                length += read;
            }

            if (length != rgb.Length - 1)
                return null;

            var exact = new byte[length];
            Array.Copy(rgb, exact, length);
            return exact;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
