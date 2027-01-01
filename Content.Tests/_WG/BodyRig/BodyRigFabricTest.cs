using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>What cloth garments have, and that it is put around parts.</summary>
[TestFixture]
public sealed class BodyRigFabricTest
{
    private const int Frame = BodyRigRules.FrameSize;

    private static readonly (byte R, byte G, byte B) Blue = (40, 80, 160);
    private static readonly (byte R, byte G, byte B) Light = (55, 100, 185);
    private static readonly (byte R, byte G, byte B) Red = (190, 30, 30);

    private BodyRigHuman _human = default!;

    [OneTimeSetUp]
    public void Load()
    {
        _human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
    }

    /// <summary>The cloth is what most of the legs is, and a stripe down them is the trim. Every facing has its own pixels.</summary>
    [Test]
    public void StripeIsTrim()
    {
        var garment = Garment((x, y, _) => x % 3 == 0 ? Red : y % 3 == 0 ? Light : Blue);
        var swatch = BodyRigSwatch.Of(garment, _human);
        Assert.That(swatch, Is.Not.Null);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            Assert.That(Colour(garment, swatch!, f, 2), Is.EqualTo(Blue), $"facing {f}");
            Assert.That(Colour(garment, swatch!, f, 4), Is.EqualTo(Light), $"facing {f}");
            for (var tone = 0; tone < BodyRigFabric.Tones; tone++)
            {
                Assert.That(Colour(garment, swatch!, f, BodyRigFabric.Tones + tone), Is.EqualTo(Red), $"facing {f}");
            }
        }
    }

    /// <summary>Boots, and what is on one side only, are no trim: that is the cloth's tones then.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public void SomeAreNoTrim(bool boots)
    {
        var garment = Garment((x, y, f) => boots ? y >= BootsTop(f) ? Red : Blue : f == 2 && x % 2 == 0 ? Red : Blue);
        var swatch = BodyRigSwatch.Of(garment, _human)!;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var tone = 0; tone < BodyRigFabric.Tones * 2; tone++)
            {
                Assert.That(Colour(garment, swatch, f, tone), Is.EqualTo(Blue), $"facing {f} tone {tone}");
            }
        }
    }

    /// <summary>The map of a garment with cloth from several sides can be kept with the sides: the garment looks the same, and the map can be had back.</summary>
    [Test]
    public void MapsFoldIntoSides([Values(false, true)] bool dark)
    {
        var rig = BodyRigHuman.Template(BodyRigTestPixels.HumanSheets());
        // In a side view the chest has the cloth of the front, and an arm is in shadow.
        rig.Parts[0].Cloth.Set(0, 2, 1, 1);
        rig.Parts[2].Cloth.Dark[BodyRigClothSides.Index(0, 2)] = dark;
        var baked = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        var art = Garment((x, y, f) => ((byte) (x * 7), (byte) (y * 7), (byte) (f * 60)));
        var sides = baked.Sides[0]!;
        var before = BodyRigFabric.Paint(baked.Maps[0], sides, f => art[f], false, rig.Canvas);
        BodyRigFabric.Fold(baked.Maps[0], sides, rig.Canvas);
        Assert.That(BodyRigFabric.Paint(null, sides, f => art[f], false, rig.Canvas), Is.EqualTo(before));
        Assert.That(BodyRigFabric.Unfold(sides, rig.Canvas), Is.EqualTo(baked.Maps[0]));
    }

    /// <summary>What has nothing on the legs has no cloth.</summary>
    [Test]
    public void ShirtHasNone()
    {
        var garment = Garment((_, _, _) => Blue);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < Frame * Frame; i++)
            {
                if (BodyRigFabric.IsLeg(_human, f, i))
                    garment[f][i * 4 + 3] = 0;
            }
        }

        Assert.That(BodyRigSwatch.Of(garment, _human), Is.Null);
    }

    /// <summary>Laid on a map, a tone is a pixel of the cloth and the rest of the map stays.</summary>
    [TestCase(32)]
    [TestCase(64)]
    public void LaysCloth(int canvas)
    {
        var garment = Garment((x, _, _) => x % 5 == 0 ? Red : Blue);
        var swatch = BodyRigSwatch.Of(garment, _human)!;
        var map = new byte[BodyRigRules.SheetBytes(canvas)];
        var tones = new byte[map.Length / 4];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < 200; i++)
            {
                tones[BodyRigRules.PixelIndex(canvas, f, 5 + i % 20, 8 + i / 20) / 4] = (byte) (i % (BodyRigFabric.Tones * 2) + 1);
            }
        }

        var laid = BodyRigFabric.Lay(map, tones, swatch, canvas);
        Assert.That(map, Is.All.Zero);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < canvas * canvas; i++)
            {
                var (x, y) = (i % canvas, i / canvas);
                var o = BodyRigRules.PixelIndex(canvas, f, x, y);
                if (tones[o / 4] == 0)
                {
                    Assert.That(laid[o + 3], Is.Zero);
                    continue;
                }

                // As the displacement shader reads it.
                var texel = (y / (canvas / Frame) + laid[o + 1] - 128) * Frame + x / (canvas / Frame) + laid[o] - 128;
                Assert.That((laid[o + 3], texel), Is.EqualTo(((byte) 255, swatch.Texel(f, tones[o / 4] - 1))));
            }
        }
    }

    private int BootsTop(int facing)
    {
        var rows = Enumerable.Range(0, Frame * Frame).Where(i => BodyRigFabric.IsLeg(_human, facing, i)).Select(i => i / Frame).ToList();
        return rows.Max() - (rows.Max() - rows.Min() + 1) / 4 + 1;
    }

    private static (byte, byte, byte) Colour(List<byte[]> garment, BodyRigSwatch swatch, int facing, int tone)
    {
        var at = swatch.Texel(facing, tone) * 4;
        Assert.That(garment[facing][at + 3], Is.EqualTo(255));
        return (garment[facing][at], garment[facing][at + 1], garment[facing][at + 2]);
    }

    private static List<byte[]> Garment(System.Func<int, int, int, (byte R, byte G, byte B)> colour)
    {
        var facings = new List<byte[]>();
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var pixels = new byte[Frame * Frame * 4];
            for (var i = 0; i < Frame * Frame; i++)
            {
                (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2]) = colour(i % Frame, i / Frame, f);
                pixels[i * 4 + 3] = 255;
            }

            facings.Add(pixels);
        }

        return facings;
    }
}
