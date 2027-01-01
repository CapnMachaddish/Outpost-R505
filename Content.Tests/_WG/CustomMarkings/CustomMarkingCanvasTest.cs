using System;
using System.Security.Cryptography;
using Content.Client._WG.CustomMarkings;
using Content.Shared._WG.CustomMarkings;
using NUnit.Framework;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using ServerCustomMarkingSystem = Content.Server._WG.CustomMarkings.CustomMarkingSystem;

namespace Content.Tests._WG.CustomMarkings;

/// <summary>Art on a 32 or a 64 canvas: 32 art is stored and hashed as it always was, and 64 art travels whole.</summary>
[TestFixture]
[TestOf(typeof(CustomMarkingArt))]
[TestOf(typeof(ServerCustomMarkingSystem))]
public sealed class CustomMarkingCanvasTest
{
    private const int Large = CustomMarkingRules.LargeFrameSize;

    private static readonly Rgba32 Red = new(255, 0, 0, 255);
    private static readonly Rgba32 Blue = new(0, 0, 255, 128);

    /// <summary>The hashes of two 32 drawings, taken from SHA-256 of their sheets before canvases had a size.</summary>
    [Test]
    public void OldHashesStayTest()
    {
        var blank = new CustomMarkingArt();
        var dot = new CustomMarkingArt();
        dot.SetPixel(0, CustomMarkingArt.South, 3, 5, Red);

        Assert.Multiple(() =>
        {
            Assert.That(blank.Size, Is.EqualTo(CustomMarkingRules.FrameSize));
            Assert.That(blank.Pixels, Has.Length.EqualTo(CustomMarkingRules.PixelBytes));
            Assert.That(blank.Erase, Has.Length.EqualTo(CustomMarkingRules.EraseBytes));
            Assert.That(blank.Glow, Has.Length.EqualTo(CustomMarkingRules.EraseBytes));
            Assert.That(ServerCustomMarkingSystem.Hash(blank), Is.EqualTo("4fe7b59af6de3b665b67788cc2f99892ab827efae3a467342b3bb4e3bc8e5bfe"));
            Assert.That(ServerCustomMarkingSystem.Hash(dot), Is.EqualTo("1f9def39fc7024f6a7d38fba33709f2b26dbba9840d1bdea626570319214f0ca"));
        });

        // An animated drawing that erases: its pixels, then its packed times, then its mask, as before.
        var art = new CustomMarkingArt();
        art.SetPixel(0, CustomMarkingArt.North, 10, 11, Blue);
        art.AddFrame(0);
        art.SetFrameTime(1, 500);
        art.SetPixel(1, CustomMarkingArt.West, 1, 2, Red);
        art.SetErased(CustomMarkingArt.East, 4, 4, true);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(art.Pixels);
        sha.AppendData(CustomMarkingRules.PackFrameTimes(art.GetFrameTimes())!);
        sha.AppendData(art.Erase);
        var expected = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        Assert.That(ServerCustomMarkingSystem.Hash(art), Is.EqualTo(expected));
    }

    /// <summary>32 art comes back from its sheet and from raw pixels exactly as it went.</summary>
    [Test]
    public void SmallRoundTripTest()
    {
        var art = new CustomMarkingArt();
        art.SetPixel(0, CustomMarkingArt.South, 0, 0, Red);
        art.SetPixel(0, CustomMarkingArt.West, 31, 31, Blue);
        art.SetGlow(0, CustomMarkingArt.South, 0, 0, true);

        var png = art.ToPng();
        using (var image = Image.Load<Rgba32>(png))
        {
            Assert.That(image.Width, Is.EqualTo(CustomMarkingRules.SheetSize));
            Assert.That(image.Height, Is.EqualTo(CustomMarkingRules.SheetSize));
        }

        var read = CustomMarkingPng.Read(png);
        var raw = CustomMarkingArt.FromPixels(art.Pixels, glow: art.Glow);
        Assert.Multiple(() =>
        {
            Assert.That(read, Is.Not.Null);
            Assert.That(read!.Size, Is.EqualTo(CustomMarkingRules.FrameSize));
            Assert.That(read.SamePixels(art), Is.True);
            Assert.That(raw, Is.Not.Null);
            Assert.That(raw!.Same(art), Is.True);
            Assert.That(CustomMarkingPng.CanvasOf(png), Is.EqualTo(CustomMarkingRules.FrameSize));
        });
    }

    /// <summary>64 art: its own layout, through raw pixels and its sheet, glow and frames and all.</summary>
    [Test]
    public void LargeRoundTripTest()
    {
        var art = new CustomMarkingArt(Large);
        Assert.Multiple(() =>
        {
            Assert.That(art.Pixels, Has.Length.EqualTo(CustomMarkingRules.PixelBytesFor(Large)));
            Assert.That(art.Glow, Has.Length.EqualTo(CustomMarkingRules.EraseBytesFor(Large)));
            Assert.That(art.OnCanvas(63, 63), Is.True);
            Assert.That(art.OnCanvas(64, 0), Is.False);
        });

        art.SetPixel(0, CustomMarkingArt.South, 63, 0, Red);
        art.SetPixel(0, CustomMarkingArt.East, 40, 50, Blue);
        art.SetGlow(0, CustomMarkingArt.East, 40, 50, true);
        art.AddFrame(0);
        art.SetPixel(1, CustomMarkingArt.West, 0, 63, Red);

        // The east facing's corner is a whole 64 down the sheet.
        var at = ((Large + 50) * Large * 2 + 40) * 4;
        Assert.That(art.Pixels[at + 2], Is.EqualTo(Blue.B));

        var raw = CustomMarkingArt.FromPixels(art.Pixels, art.GetFrameTimes(), glow: art.Glow, size: Large);
        var read = CustomMarkingPng.Read(art.ToPng(), Large);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Is.Not.Null);
            Assert.That(raw!.Same(art), Is.True);
            Assert.That(read, Is.Not.Null);
            Assert.That(read!.Size, Is.EqualTo(Large));
            Assert.That(read.SamePixels(art), Is.True);
            Assert.That(read.Frames, Is.EqualTo(2));
            Assert.That(CustomMarkingPng.CanvasOf(art.ToPng()), Is.EqualTo(Large));

            // A 64 sheet read as 32 art is refused rather than misread, and so is a canvas that doesn't exist.
            Assert.That(CustomMarkingArt.FromPixels(art.Pixels, art.GetFrameTimes(), glow: art.Glow), Is.Null);
            Assert.That(CustomMarkingArt.FromPixels(art.Pixels, size: 48), Is.Null);
        });
    }

    /// <summary>A 64 sheet is only read for a 64 canvas, and the noisiest one a marking can be still fits the size limit.</summary>
    [Test]
    public void LargeSheetTest()
    {
        var random = new Random(64);
        var art = new CustomMarkingArt(Large);
        random.NextBytes(art.Pixels);
        Assert.That(CustomMarkingPng.Read(art.ToPng()), Is.Null, "read as 32 art, it is too big");

        var pixels = new byte[CustomMarkingRules.PixelBytesFor(Large) * CustomMarkingRules.MaxFrames];
        random.NextBytes(pixels);
        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = byte.MaxValue;
        }

        var times = new int[CustomMarkingRules.MaxFrames];
        Array.Fill(times, 200);
        var noisy = CustomMarkingArt.FromPixels(pixels, times, size: Large);
        Assert.That(noisy, Is.Not.Null);
        var png = noisy!.ToPng();
        Assert.Multiple(() =>
        {
            Assert.That(png, Has.Length.GreaterThan(CustomMarkingPng.MaxFileBytes), "the 32 limit doesn't hold it");
            Assert.That(CustomMarkingPng.Read(png, Large)?.SamePixels(noisy), Is.True);
        });
    }

    /// <summary>A 64 mask lies over a 64 sprite pixel for pixel, and counts a 64 body's pixels.</summary>
    [Test]
    public void LargeMaskTest()
    {
        var mask = new byte[CustomMarkingRules.EraseBytesFor(Large)];
        CustomMarkingErase.Set(mask, CustomMarkingArt.West, 63, 62, true, Large);
        Assert.That(CustomMarkingErase.LeavesEnough(mask, new byte[mask.Length], new byte[mask.Length]), Is.True);
        Assert.That(CustomMarkingErase.LeavesEnough(mask, mask, new byte[mask.Length]), Is.False, "the last facing counts");

        using var image = Image.Load<Rgba32>(CustomMarkingErase.ToPng(mask, Large, Large, Large));
        Assert.That(image[Large * 2 - 1, Large * 2 - 2].A, Is.EqualTo(byte.MaxValue));
    }

    /// <summary>A 64 drawing never hashes as a 32 one, even where the bytes would be the same length.</summary>
    [Test]
    public void LargeHashDiffersTest()
    {
        var large = new CustomMarkingArt(Large);
        large.SetPixel(0, CustomMarkingArt.South, 3, 5, Red);

        // One 64 frame is as many bytes as four 32 frames.
        var small = CustomMarkingArt.FromPixels(large.Pixels, new[] { 200, 200, 200, 200 });
        Assert.That(small, Is.Not.Null);

        var largeHash = ServerCustomMarkingSystem.Hash(large);
        Assert.Multiple(() =>
        {
            Assert.That(CustomMarkingRules.IsValidHash(largeHash), Is.True);
            Assert.That(largeHash, Is.Not.EqualTo(ServerCustomMarkingSystem.Hash(small!)));
            Assert.That(largeHash, Is.Not.EqualTo(Convert.ToHexString(SHA256.HashData(large.Pixels)).ToLowerInvariant()),
                "the size goes into the hash");
            Assert.That(largeHash, Is.EqualTo(ServerCustomMarkingSystem.Hash(large.Clone())));
            Assert.That(large.Fingerprint(), Is.Not.EqualTo(new CustomMarkingArt(Large).Fingerprint()));
        });
    }

    /// <summary>Moving art between canvases puts 32 art in the frame's corner and takes it back out whole.</summary>
    [Test]
    public void ResizeTest()
    {
        var art = new CustomMarkingArt();
        art.SetPixel(0, CustomMarkingArt.North, 0, 0, Red);
        art.SetGlow(0, CustomMarkingArt.North, 0, 0, true);
        art.SetPixel(0, CustomMarkingArt.South, 31, 31, Blue);

        var large = art.Resized(Large, 16, 24);
        Assert.Multiple(() =>
        {
            Assert.That(large.Size, Is.EqualTo(Large));
            Assert.That(large.GetPixel(0, CustomMarkingArt.North, 16, 24), Is.EqualTo(Red));
            Assert.That(large.IsGlowing(0, CustomMarkingArt.North, 16, 24), Is.True);
            Assert.That(large.GetPixel(0, CustomMarkingArt.South, 47, 55), Is.EqualTo(Blue));
            Assert.That(large.Resized(CustomMarkingRules.FrameSize, -16, -24).Same(art), Is.True);
        });
    }
}
