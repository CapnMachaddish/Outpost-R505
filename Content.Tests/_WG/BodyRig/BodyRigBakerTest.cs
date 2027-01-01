using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Tests._WG.BodyRig;

/// <summary>Clothing maps baked from the shipped human sprites.</summary>
[TestFixture]
[TestOf(typeof(BodyRigBaker))]
public sealed class BodyRigBakerTest
{
    private List<byte[]> _sheets = default!;
    private BodyRigHuman _human = default!;

    [OneTimeSetUp]
    public void LoadHuman()
    {
        _sheets = BodyRigTestPixels.HumanSheets();
        _human = new BodyRigHuman(_sheets);
    }

    /// <summary>All of a body burns, and nothing far from it; a human's own flames are as drawn.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void FlamesCoverTheBody(bool large)
    {
        var rig = large ? LargeHuman() : BodyRigHuman.Template(_sheets);
        // Something off to a side, such as a tail.
        var wide = rig.Clone();
        var tail = new BodyRigPart { Name = "tail", Kind = BodyRigKind.Tail, Parent = 0, Pixels = new byte[BodyRigRules.SheetBytes(rig.Canvas)] };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < 20; i++)
            {
                tail.Pixels[BodyRigRules.PixelIndex(rig.Canvas, f, 1 + i % 5, rig.Canvas - 8 + i / 5) + 3] = 255;
            }
        }

        wide.Parts.Add(tail);
        foreach (var body in new[] { rig, wide })
        {
            var map = BodyRigBaker.Bake(body, _human, BodyRigRules.AllPresent(body)).Fire;
            for (var i = 0; i < body.Canvas * body.Canvas * BodyRigRules.Facings; i++)
            {
                var (f, x, y) = (i / (body.Canvas * body.Canvas), i % body.Canvas, i / body.Canvas % body.Canvas);
                var o = BodyRigRules.PixelIndex(body.Canvas, f, x, y);
                var opaque = body.Parts.Exists(part => BodyRigRules.Opaque(part, body.Canvas, f, x, y));
                if (map[o + 3] == 0)
                {
                    Assert.That(opaque, Is.False, $"{f}: {x}, {y} doesn't burn");
                    continue;
                }

                var sx = x / (body.Canvas / 32) + map[o] - 128;
                var sy = y / (body.Canvas / 32) + map[o + 1] - 128;
                Assert.That(sx is >= 0 and < 32 && sy is >= 0 and < 32, Is.True);
                if (opaque && body == rig)
                    Assert.That((sx, sy), Is.EqualTo((x - body.FrameX, y - body.FrameY)));
            }

            Assert.That(map[BodyRigRules.PixelIndex(body.Canvas, 0, body.Canvas - 1, 0) + 3], Is.Zero);
        }
    }

    private static IEnumerable<(int Slot, int Facing, int X, int Y, int Sx, int Sy)> Drawn(BodyRigBaked baked)
    {
        for (var s = 0; s < baked.Maps.Length; s++)
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                for (var y = 0; y < baked.Canvas; y++)
                {
                    for (var x = 0; x < baked.Canvas; x++)
                    {
                        var o = BodyRigRules.PixelIndex(baked.Canvas, f, x, y);
                        if (baked.Maps[s][o + 3] == 0)
                            continue;

                        yield return (s, f, x, y,
                            x / baked.Scale + baked.Maps[s][o] - 128,
                            y / baked.Scale + baked.Maps[s][o + 1] - 128);
                    }
                }
            }
        }
    }

    /// <summary>The human template moved into a 64 canvas with its frame at the bottom middle.</summary>
    private BodyRigData LargeHuman()
    {
        var rig = BodyRigHuman.Template(_sheets);
        rig.Canvas = BodyRigRules.MaxCanvas;
        rig.FrameX = 16;
        rig.FrameY = 32;
        foreach (var part in rig.Parts)
        {
            var large = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                for (var y = 0; y < BodyRigRules.FrameSize; y++)
                {
                    for (var x = 0; x < BodyRigRules.FrameSize; x++)
                    {
                        System.Array.Copy(part.Pixels, BodyRigRules.PixelIndex(BodyRigRules.FrameSize, f, x, y),
                            large, BodyRigRules.PixelIndex(rig.Canvas, f, x + rig.FrameX, y + rig.FrameY), 4);
                    }
                }
            }

            part.Pixels = large;
        }

        return rig;
    }

    /// <summary>Parts that hang from each other, as an edit may have them for a moment, are no reason to bake forever.</summary>
    [Test]
    public void BakesLoops()
    {
        var rig = BodyRigHuman.Template(_sheets);
        rig.Parts[2].Parent = 3;
        rig.Parts[3].Parent = 2;
        rig.Parts[0].WearAll(BodyRigWear.Wrap);
        Assert.That(System.Threading.Tasks.Task.Run(() => BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig))).Wait(20000), Is.True);
    }

    /// <summary>The largest body there can be is let through, in PNGs of noise too, which are larger than what they hold.</summary>
    [Test]
    public void LargestBodyDecodes()
    {
        var noise = new byte[BodyRigRules.SheetBytes(BodyRigRules.MaxCanvas)];
        new System.Random(1).NextBytes(noise);
        for (var i = 3; i < noise.Length; i += 4)
        {
            noise[i] = 255;
        }

        var rig = new BodyRigData { Canvas = BodyRigRules.MaxCanvas };
        for (var i = 0; i < BodyRigRules.MaxPartsCap; i++)
        {
            rig.Parts.Add(new BodyRigPart { Kind = i == 0 ? BodyRigKind.Torso : BodyRigKind.None, Parent = i == 0 ? -1 : 0, Pixels = noise });
        }

        var walk = new BodyRigAnimation();
        rig.Animations.Add(walk);
        for (var i = 0; i < BodyRigRules.MaxRedrawn; i++)
        {
            if (i % BodyRigRules.MaxPartsCap == 0)
                walk.Frames.Add(new BodyRigFrame());

            walk.Frames[^1].Parts.Add(new BodyRigFramePart { Part = i % BodyRigRules.MaxPartsCap, Pixels = noise });
        }

        Assert.That(walk.Frames, Has.Count.LessThanOrEqualTo(BodyRigRules.MaxFramesCap));

        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigTestPixels.Read), Is.Not.Null);

        // What isn't finished yet may have more of it.
        walk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 0, Pixels = noise } } });
        var over = BodyRigCodec.Encode(rig, true);
        Assert.That(BodyRigCodec.Decode(over, BodyRigTestPixels.Read, caps: BodyRigCaps.Ordinary), Is.Null, "It is over what every account may have.");
        Assert.That(BodyRigCodec.Decode(over, BodyRigTestPixels.Read), Is.Not.Null, "It may be of an account with more.");
        Assert.That(BodyRigCodec.Decode(over, BodyRigTestPixels.Read, true), Is.Not.Null);
    }

    /// <summary>What is drawn out of a body by itself is what the whole has, and the rest is left out.</summary>
    [Test]
    public void PartsOfABakeAreAsInTheWhole([Values(false, true)] bool posed)
    {
        var rig = LargeHuman();
        rig.Parts[0].WearAll(BodyRigWear.Wrap);
        var present = BodyRigRules.AllPresent(rig);
        var standing = BodyRigBaker.Bake(rig, _human, present);
        var frame = posed ? new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 1, X = new[] { 2, 2, 2, 2 } } } } : null;
        var whole = BodyRigBaker.Bake(rig, _human, present, frame, standing);
        foreach (var drawn in new[] { BodyRigDrawn.Body, BodyRigDrawn.Fire, BodyRigDrawn.Masks, BodyRigBaker.SlotOf(0), BodyRigBaker.SlotOf(1) | BodyRigBaker.SlotOf(3) })
        {
            var some = BodyRigBaker.Bake(rig, _human, present, frame, standing, drawn);
            Assert.That(some.Body, Is.EqualTo((drawn & BodyRigDrawn.Body) != 0 ? whole.Body : Array.Empty<byte>()), $"{drawn}");
            Assert.That(some.Fire, Is.EqualTo((drawn & BodyRigDrawn.Fire) != 0 ? whole.Fire : Array.Empty<byte>()), $"{drawn}");
            Assert.That(some.Masks.Keys, Is.EquivalentTo((drawn & BodyRigDrawn.Masks) != 0 ? whole.Masks.Keys.ToArray() : Array.Empty<int>()), $"{drawn}");
            for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
            {
                Assert.That(some.Maps[s], Is.EqualTo(drawn.HasSlot(s) ? whole.Maps[s] : Array.Empty<byte>()), $"{drawn} {s}");
                Assert.That(some.ShortMaps[s], Is.EqualTo(drawn.HasSlot(s) ? whole.ShortMaps[s] : null), $"{drawn} {s}");
                Assert.That(some.Tones[s], Is.EqualTo(drawn.HasSlot(s) ? whole.Tones[s] : null), $"{drawn} {s}");
            }
        }
    }

    /// <summary>The file of a body's art can be read, has every picture where it says, and each only once.</summary>
    [Test]
    public void ArtIsPackedOnce()
    {
        var rig = LargeHuman();
        var baked = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        var empty = new byte[baked.Body.Length];
        var states = new BodyRigState[]
        {
            new("body", new[] { baked.Body }), new("nothing", new[] { empty }), new("again", new[] { baked.Body }),
            new("two", new[] { baked.Maps[1], empty }, new[] { 0.4f, 0.2f }),
        };
        var art = new BodyRigArt(rig.Canvas, states, true);
        using var image = Image.Load<Rgba32>(new MemoryStream(art.Data));
        var pixels = BodyRigTestPixels.Read(image);
        foreach (var state in states)
        {
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                for (var i = 0; i < state.Frames.Count; i++)
                {
                    var corner = art.Corners[state.Name][f][i];
                    for (var y = 0; y < rig.Canvas; y++)
                    {
                        var there = pixels.AsSpan(((corner.Y + y) * image.Width + corner.X) * 4, rig.Canvas * 4);
                        Assert.That(there.SequenceEqual(state.Frames[i].AsSpan(BodyRigRules.PixelIndex(rig.Canvas, f, 0, y), rig.Canvas * 4)), Is.True,
                            $"{state.Name} facing {f} frame {i} row {y}");
                    }
                }
            }
        }

        Assert.That(art.Corners.Values.SelectMany(corners => corners).SelectMany(frames => frames).Distinct().Count(), Is.EqualTo(6), "Four of the body, nothing, and one of the map, which is the same all around for a human.");
        Assert.That(art.Bytes, Is.EqualTo(image.Width * image.Height * 4), "What it takes up.");
        Assert.That(art.Prints["body"], Is.EqualTo(art.Prints["again"]).And.EqualTo(BodyRigArt.PrintOf(baked.Body, rig.Canvas)));
        Assert.That(art.Prints["body"], Is.Not.EqualTo(art.Prints["nothing"]));
        Assert.That(art.Prints.ContainsKey("two"), Is.False);
    }

    [Test]
    public void TemplateIsValid()
    {
        Assert.That(BodyRigRules.Validate(BodyRigHuman.Template(_sheets), BodyRigRules.Limits.Default), Is.Null);
        Assert.That(BodyRigRules.Validate(LargeHuman(), BodyRigRules.Limits.Default), Is.Null);
    }

    /// <summary>Every client bakes every body it sees, so the largest body must bake quickly.</summary>
    [Test]
    public void LargestBodyBakesQuickly()
    {
        var rig = LargeHuman();
        while (rig.Parts.Count < BodyRigRules.MaxPartsCap)
        {
            var extra = rig.Parts[2 + rig.Parts.Count % 8].Clone();
            extra.Kind = BodyRigKind.None;
            rig.Parts.Add(extra);
        }

        BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        watch.Stop();

        TestContext.Out.WriteLine($"24 parts on a 64 canvas baked in {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(1000));
    }

    /// <summary>A human drawn through its own maps wears every garment exactly as drawn, at either canvas size.</summary>
    [Test]
    public void HumanMapsAreIdentity([Values(false, true)] bool large)
    {
        var rig = large ? LargeHuman() : BodyRigHuman.Template(_sheets);
        var baked = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        Assert.That(baked.Scale, Is.EqualTo(large ? 2 : 1));

        var outer = System.Array.IndexOf(BodyRigRules.WarpedSlots, "outerClothing");
        var covered = new HashSet<(int, int, int)>();
        foreach (var (slot, facing, x, y, sx, sy) in Drawn(baked))
        {
            Assert.That((sx, sy), Is.EqualTo((x - rig.FrameX, y - rig.FrameY)),
                $"{BodyRigRules.WarpedSlots[slot]} facing {facing} at {x},{y}");

            if (slot == outer)
                covered.Add((facing, sx, sy));
        }

        // Outer clothing dresses every human part, so the whole frame is drawn.
        Assert.That(covered, Has.Count.EqualTo(BodyRigRules.Facings * BodyRigRules.FrameSize * BodyRigRules.FrameSize));
    }

    /// <summary>
    /// On a body with arms moved out and a second pair of arms, a part's own pixels only ever show cloth of the
    /// human part it wears: a sleeve never picks up chest cloth.
    /// </summary>
    [Test]
    public void PartsWearOnlyTheirOwnCloth()
    {
        var rig = BodyRigHuman.Template(_sheets);
        foreach (var index in new[] { 2, 3, 8, 9 })
        {
            var arm = rig.Parts[index];
            var side = arm.Side == BodyRigSide.Right ? -2 : 2;
            arm.Pixels = Shift(arm.Pixels, side, 0);

            var extra = arm.Clone();
            extra.Pixels = Shift(arm.Pixels, 0, 6);
            rig.Parts.Add(extra);
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);

        var baked = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        var showing = BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig));
        var top = TopParts(rig, showing);
        var checkedPixels = 0;
        foreach (var (slot, facing, x, y, sx, sy) in Drawn(baked))
        {
            Assert.That(sx is >= 0 and < BodyRigRules.FrameSize && sy is >= 0 and < BodyRigRules.FrameSize,
                $"{BodyRigRules.WarpedSlots[slot]} facing {facing} at {x},{y} samples outside the frame");

            var part = top[facing][y * rig.Canvas + x];
            if (part < 0)
                continue;

            var cell = _human.Cell[facing][sy * BodyRigRules.FrameSize + sx];
            Assert.That((BodyRigWear) (cell + 1), Is.EqualTo(rig.Parts[part].Wears[slot]),
                $"{BodyRigRules.WarpedSlots[slot]} facing {facing} at {x},{y} on {rig.Parts[part].Name}");
            checkedPixels++;
        }

        Assert.That(checkedPixels, Is.GreaterThan(500));
    }

    /// <summary>A limb bare in one slot loses that slot's cloth only, and one that takes another's samples it.</summary>
    [Test]
    public void SlotsAreWornApart()
    {
        var rig = BodyRigHuman.Template(_sheets);
        var leg = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Left);
        var before = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        rig.Parts[leg].Wears[0] = BodyRigWear.None;
        var bare = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        rig.Parts[leg].Wears[0] = BodyRigWear.RLeg;
        var swapped = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));

        Assert.That(Cloth(bare), Is.Zero);
        Assert.That(Cloth(before), Is.GreaterThan(0));
        Assert.That(Cloth(swapped), Is.GreaterThan(0));
        Assert.That(swapped.Maps[0], Is.Not.EqualTo(before.Maps[0]));
        for (var s = 1; s < before.Maps.Length; s++)
        {
            Assert.That(bare.Maps[s], Is.EqualTo(before.Maps[s]), BodyRigRules.WarpedSlots[s]);
            Assert.That(swapped.Maps[s], Is.EqualTo(before.Maps[s]), BodyRigRules.WarpedSlots[s]);
        }

        // The leg's pixels the uniform dresses, from the front, where its boot isn't over it.
        int Cloth(BodyRigBaked baked)
        {
            var top = TopParts(rig, BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig)));
            return Drawn(baked).Count(p => p.Item1 == 0 && p.Item2 == 0 && top[0][p.Item4 * rig.Canvas + p.Item3] == leg);
        }
    }

    /// <summary>Of several limbs in the same cloth each has the whole of it, in side views too, where one of a human's is hidden.</summary>
    [Test]
    public void LimbsShareCloth()
    {
        var rig = LargeHuman();
        var legs = rig.Parts.Where(p => p.Kind == BodyRigKind.Leg).ToList();
        foreach (var leg in legs)
        {
            var hind = leg.Clone();
            hind.Pixels = Shift(hind.Pixels, 14, 0, rig.Canvas);
            rig.Parts.Add(hind);
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        var baked = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < rig.Parts.Count; i++)
            {
                if (rig.Parts[i].Kind == BodyRigKind.Leg)
                    Assert.That(Clothed(rig, baked.Maps[0], f, i), Is.GreaterThan(0.9), $"{rig.Parts[i].Name} {i} facing {f}");
            }
        }
    }

    /// <summary>
    /// Clothing hangs over a segment from the torso it is on, and garments with legs are wrapped around it. Shorter
    /// ones leave it and the legs on it bare.
    /// </summary>
    [Test]
    public void SegmentsAreWrapped()
    {
        var rig = LargeHuman();
        var without = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        Assert.That(without.ShortMaps, Has.All.Null);

        var barrel = rig.Parts.Count;
        var segment = new BodyRigPart { Kind = BodyRigKind.Segment, Parent = 0, Pixels = new byte[BodyRigRules.SheetBytes(rig.Canvas)] };
        segment.WearAll(BodyRigRules.DefaultWear(segment.Kind, segment.Side));
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            segment.Order[f] = 3;
            for (var i = 0; i < 30 * 10; i++)
            {
                var o = BodyRigRules.PixelIndex(rig.Canvas, f, 10 + i % 30, 49 + i / 30);
                segment.Pixels[o] = segment.Pixels[o + 1] = segment.Pixels[o + 2] = segment.Pixels[o + 3] = 255;
            }
        }

        rig.Parts.Add(segment);
        var leg = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg);
        rig.Parts[leg].Parent = barrel;
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);

        var baked = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        Assert.That(baked.ShortMaps.Select(m => m != null), Is.EqualTo(new[] { true, true, false, false }), "Gloves and shoes don't wrap.");
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            // What is the barrel's, and not the torso's that hangs over it, has a tone, in the garment's map alone.
            var top = TopParts(rig, BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig)))[f];
            var below = Enumerable.Range(0, top.Length).Where(i => top[i] == barrel && !BodyRigRules.Opaque(rig.Parts[0], rig.Canvas, f, i % rig.Canvas, i / rig.Canvas)).ToList();
            Assert.That(below, Is.Not.Empty);
            Assert.That(below, Is.All.Matches<int>(i => baked.Tones[0]![Sheet(f, i)] is >= 1 and <= BodyRigFabric.Tones * 2), $"Barrel facing {f}");
            Assert.That(below, Is.All.Matches<int>(i => baked.Maps[0][Sheet(f, i) * 4 + 3] == 0 && baked.ShortMaps[0]![Sheet(f, i) * 4 + 3] == 0));
            Assert.That(below.Exists(i => baked.Tones[0]![Sheet(f, i)] > BodyRigFabric.Tones), Is.EqualTo(f >= 2), $"Trim facing {f}");
            Assert.That(Clothed(rig, baked.ShortMaps[0]!, f, leg), Is.Zero, $"Leg facing {f}");
            Assert.That(Clothed(rig, baked.Maps[3], f, barrel), Is.Zero, $"Shoes facing {f}");
        }

        Assert.That(baked.Tones.Select(t => t != null), Is.EqualTo(new[] { true, true, false, false }));

        // The shirt keeps all it had on the torso, also where the barrel is drawn over it.
        foreach (var map in new[] { baked.Maps[0], baked.ShortMaps[0]! })
        {
            Assert.That(Covered(map, barrel), Is.GreaterThan(0));
            Assert.That(Covered(map, barrel), Is.EqualTo(Covered(without.Maps[0], barrel)));
        }

        segment.WearAll(BodyRigWear.None);
        var bare = BodyRigBaker.Bake(rig, _human, BodyRigRules.AllPresent(rig));
        Assert.That(bare.ShortMaps, Has.All.Null);
        Assert.That(Covered(bare.Maps[0], barrel), Is.EqualTo(Covered(without.Maps[0], barrel)), "Clothing hangs over a bare one too.");
        Assert.That(Clothed(rig, bare.Maps[0], 0, barrel), Is.LessThan(0.5));

        int Sheet(int facing, int i)
        {
            return BodyRigRules.PixelIndex(rig.Canvas, facing, i % rig.Canvas, i / rig.Canvas) / 4;
        }

        // Pixels of cloth from the front where the barrel is over the torso and nothing else is.
        int Covered(byte[] map, int over)
        {
            var count = 0;
            for (var i = 0; i < rig.Canvas * rig.Canvas; i++)
            {
                int x = i % rig.Canvas, y = i / rig.Canvas;
                var parts = Enumerable.Range(0, rig.Parts.Count).Where(p => BodyRigRules.Opaque(rig.Parts[p], rig.Canvas, 0, x, y));
                if (parts.SequenceEqual(new[] { 0, over }) && map[BodyRigRules.PixelIndex(rig.Canvas, 0, x, y) + 3] > 0)
                    count++;
            }

            return count;
        }
    }

    /// <summary>The share of a part's pixels in sight that a map puts cloth on; all of it when none is in sight.</summary>
    private static double Clothed(BodyRigData rig, byte[] map, int facing, int part)
    {
        var top = TopParts(rig, BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig)))[facing];
        var pixels = Enumerable.Range(0, top.Length).Where(i => top[i] == part).ToList();
        return pixels.Count == 0 ? 1 : pixels.Average(i => map[BodyRigRules.PixelIndex(rig.Canvas, facing, i % rig.Canvas, i / rig.Canvas) + 3] > 0 ? 1.0 : 0.0);
    }

    /// <summary>The part drawn on top at each canvas pixel among those at body depth, per facing.</summary>
    private static int[][] TopParts(BodyRigData rig, bool[] showing)
    {
        var top = new int[BodyRigRules.Facings][];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            top[f] = new int[rig.Canvas * rig.Canvas];
            System.Array.Fill(top[f], -1);
            var order = new List<int>();
            for (var i = 0; i < rig.Parts.Count; i++)
            {
                if (showing[i] && rig.Parts[i].Depth[f] == BodyRigDepth.Body)
                    order.Add(i);
            }

            var facing = f;
            order.Sort((a, b) => rig.Parts[a].Order[facing] != rig.Parts[b].Order[facing]
                ? rig.Parts[a].Order[facing].CompareTo(rig.Parts[b].Order[facing])
                : a.CompareTo(b));

            foreach (var i in order)
            {
                for (var y = 0; y < rig.Canvas; y++)
                {
                    for (var x = 0; x < rig.Canvas; x++)
                    {
                        if (BodyRigRules.Opaque(rig.Parts[i], rig.Canvas, f, x, y))
                            top[f][y * rig.Canvas + x] = i;
                    }
                }
            }
        }

        return top;
    }

    private static byte[] Shift(byte[] pixels, int dx, int dy, int size = BodyRigRules.FrameSize)
    {
        var shifted = new byte[pixels.Length];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var tx = x + dx;
                    var ty = y + dy;
                    if (tx < 0 || tx >= size || ty < 0 || ty >= size)
                        continue;

                    System.Array.Copy(pixels, BodyRigRules.PixelIndex(size, f, x, y), shifted, BodyRigRules.PixelIndex(size, f, tx, ty), 4);
                }
            }
        }

        return shifted;
    }
}
