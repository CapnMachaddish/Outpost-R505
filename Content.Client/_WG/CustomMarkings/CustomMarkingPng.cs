using System.IO;
using System.Numerics;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.MappingMode;
using Robust.Client.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.CustomMarkings;

/// <summary>Reads marking art from PNG: sheets the server sends, and files a player imports.</summary>
public static class CustomMarkingPng
{
    /// <summary>Largest file the importer will try to read: room for a sheet of every frame, however noisy.</summary>
    public const int MaxFileBytes = 1024 * 1024;

    /// <summary><see cref="MaxFileBytes"/> for a canvas of another size.</summary>
    public static int MaxFileBytesFor(int canvas)
    {
        return MaxFileBytes / CustomMarkingRules.PixelBytes * CustomMarkingRules.PixelBytesFor(canvas);
    }

    /// <summary>Art from a PNG of a whole sheet or of one facing; null for anything else.</summary>
    /// <param name="canvas">The canvas the image is for; <see cref="CanvasOf"/> tells it for a stored sheet.</param>
    public static CustomMarkingArt? Read(byte[] png, int canvas = CustomMarkingRules.FrameSize)
    {
        if (png.Length > MaxFileBytesFor(canvas) || !HasArtSize(png, canvas))
            return null;

        try
        {
            if (CustomMarkingColorSpace.Read(png) is { } space)
                return ReadConverted(png, space, canvas);

            using var image = Image.Load<Rgba32>(new MemoryStream(png, false));
            return CustomMarkingArt.FromImage(image.Width, image.Height, image.GetPixelSpan(), canvas);
        }
        catch (Exception)
        {
            // Not an image ImageSharp can read.
            return null;
        }
    }

    /// <summary>
    /// Whether the PNG's header gives the size of one facing or of a sheet of frames, read before decoding so an
    /// image of any other size never gets its pixels allocated.
    /// </summary>
    private static bool HasArtSize(byte[] png, int canvas)
    {
        if (!WGMappingPngHeader.TryReadSize(png, out var width, out var height))
            return false;

        if (width == canvas && height == canvas)
            return true;

        var sheet = CustomMarkingRules.SheetSizeFor(canvas);
        return width == sheet && height % sheet == 0 && height / sheet <= CustomMarkingRules.MaxFrames;
    }

    /// <summary>The canvas a sheet as <see cref="CustomMarkingArt.ToPng"/> makes is for, read off its width.</summary>
    public static int CanvasOf(byte[] png)
    {
        return WGMappingPngHeader.TryReadSize(png, out var width, out _)
               && width == CustomMarkingRules.SheetSizeFor(CustomMarkingRules.LargeFrameSize)
            ? CustomMarkingRules.LargeFrameSize
            : CustomMarkingRules.FrameSize;
    }

    /// <summary>Whether the PNG is a sheet for the large canvas, which only a character with a body of that size can use.</summary>
    public static bool NeedsLargeBody(byte[] png, int canvas)
    {
        return canvas < CustomMarkingRules.LargeFrameSize
               && CanvasOf(png) == CustomMarkingRules.LargeFrameSize
               && HasArtSize(png, CustomMarkingRules.LargeFrameSize);
    }

    /// <summary>Reads a PNG saved in another colour space at full depth and brings its pixels to sRGB.</summary>
    private static CustomMarkingArt? ReadConverted(byte[] png, CustomMarkingColorSpace space, int canvas)
    {
        using var image = Image.Load<Rgba64>(new MemoryStream(png, false));
        var stored = image.GetPixelSpan();
        var pixels = new Rgba32[stored.Length];
        for (var i = 0; i < stored.Length; i++)
        {
            var pixel = stored[i];
            var srgb = space.ToSrgb(new Vector3(pixel.R, pixel.G, pixel.B) / ushort.MaxValue);
            pixels[i] = new Rgba32(Channel(srgb.X), Channel(srgb.Y), Channel(srgb.Z), (byte) (pixel.A >> 8));
        }

        return CustomMarkingArt.FromImage(image.Width, image.Height, pixels, canvas);

        static byte Channel(float value)
        {
            return (byte) Math.Clamp(MathF.Round(value * byte.MaxValue), byte.MinValue, byte.MaxValue);
        }
    }
}
