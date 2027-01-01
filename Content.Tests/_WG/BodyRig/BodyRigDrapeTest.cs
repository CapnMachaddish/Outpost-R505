using System;
using System.Linq;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.BodyRig;

/// <summary>Cloaks laid over a body and split where its tail comes out.</summary>
[TestFixture]
[TestOf(typeof(BodyRigDrape))]
public sealed class BodyRigDrapeTest
{
    private const int Canvas = BodyRigRules.MaxCanvas;
    private const int Size = BodyRigRules.FrameSize;
    private const int Behind = 1;
    private const int Bare = -1;

    /// <summary>A trunk 16 wide and 28 high in the middle of the canvas, and a tail of these blocks.</summary>
    private static BodyRigData Body(params (int Left, int Top, int Width, int Height)[] tail)
    {
        var rig = new BodyRigData { Canvas = Canvas, FrameX = 16, FrameY = 32 };
        rig.Parts.Add(Part(BodyRigKind.Torso, (24, 34, 16, 28)));
        rig.Parts.Add(Part(BodyRigKind.Head, (28, 26, 8, 8)));
        if (tail.Length > 0)
            rig.Parts.Add(Part(BodyRigKind.Tail, tail));

        return rig;
    }

    private static BodyRigPart Part(BodyRigKind kind, params (int Left, int Top, int Width, int Height)[] blocks)
    {
        var part = new BodyRigPart { Kind = kind, Pixels = new byte[BodyRigRules.SheetBytes(Canvas)] };
        foreach (var (left, top, width, height) in blocks)
        {
            for (var i = 0; i < width * height; i++)
            {
                part.Pixels.AsSpan(BodyRigRules.PixelIndex(Canvas, Behind, left + i % width, top + i / width), 4).Fill(255);
            }
        }

        return part;
    }

    /// <summary>A cloak that is a block of its art, 20 wide from column 6, from row 4 to a hem in row 27.</summary>
    private static readonly bool[] Cloak = Enumerable.Range(0, Size * Size).Select(i => i % Size is >= 6 and < 26 && i / Size is >= 4 and < 28).ToArray();

    private static readonly BodyRigBox Box = new(22, 36, 20, 24, BodyRigHold.Top, BodyRigStretch.Drape);

    private static int[] Lay(BodyRigData rig, BodyRigBox box, BodyRigPlace place = default)
    {
        return BodyRigDrape.Lay(rig, BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig)), Behind, box, place, Cloak, Size);
    }

    private static int At(int[] laid, int x, int y)
    {
        return laid[y * Canvas + x];
    }

    /// <summary>A tail that goes up and to the right from the middle of the trunk.</summary>
    private static BodyRigData Tailed()
    {
        return Body((30, 46, 14, 3), (42, 34, 3, 13));
    }

    [Test]
    public void FindsTheRoot()
    {
        (double X, double Y, double Thick)? Root(BodyRigData rig) => BodyRigDrape.Root(rig, BodyRigRules.Showing(rig, BodyRigRules.AllPresent(rig)), Behind);
        Assert.That(Root(Body()), Is.Null, "There is no tail.");
        Assert.That(Root(Body((50, 40, 5, 5))), Is.Null, "It isn't on the body.");
        var root = Root(Tailed())!.Value;
        Assert.That(root.X, Is.EqualTo(31.5), "Near the middle it is in the middle.");
        Assert.That(root.Y, Is.EqualTo(47).Within(1), "It is the end on the body.");
        Assert.That(Root(Body((25, 46, 3, 3), (10, 46, 15, 3)))!.Value.X, Is.EqualTo(27).Within(1), "One at the side is at the side.");
        var fan = Root(Body((14, 40, 12, 3), (38, 40, 12, 3), (24, 44, 16, 3), (22, 41, 3, 5), (39, 41, 3, 5)))!.Value;
        Assert.That(fan.X, Is.EqualTo(31.5), "A fan comes out of the middle.");
        var rig = Tailed();
        Assert.That(BodyRigDrape.Root(rig, new[] { true, true, false }, Behind), Is.Null, "A lost tail has no root.");
        Assert.That(BodyRigDrape.Root(rig, new[] { true, true, true }, 0), Is.Null, "Nor has one that isn't seen.");
    }

    /// <summary>A box moved off the canvas shows the part of the cloak that is still on it, and none puts anything in the way of that.</summary>
    [Test]
    public void BoxesCanBeOffTheCanvas()
    {
        var rig = Tailed();
        var whole = Lay(rig, Box with { Top = 0 });
        var cut = Lay(rig, Box with { Top = -3 });
        Assert.That(At(whole, 31, 0) / Size, Is.EqualTo(4), "At the edge its first row is the cloak's.");
        Assert.That(At(cut, 31, 0) / Size, Is.EqualTo(7), "Over it, the first rows are lost.");

        foreach (var stretch in new[] { BodyRigStretch.Drape, BodyRigStretch.Split })
        {
            foreach (var at in new[] { -200, -24, -1, 0, 1, 40, 63, 64, 200 })
            {
                foreach (var other in new[] { -90, -3, 0, 50, 90 })
                {
                    foreach (var root in new[] { -1, 0, 63 })
                    {
                        var box = Box with { Left = other, Top = at, Stretch = stretch, RootX = root, RootY = root };
                        Assert.That(() => Lay(rig, box, new BodyRigPlace { Move = new Vector2i(other, at) }), Throws.Nothing, $"{box}");
                    }
                }
            }
        }
    }

    [Test]
    public void SplitsAtTheTail()
    {
        var plain = Lay(Body(), Box);
        var split = Lay(Tailed(), Box);
        Assert.Multiple(() =>
        {
            Assert.That(At(plain, 31, 55), Is.Not.EqualTo(Bare), "Without a tail it is whole.");
            Assert.That(At(split, 31, 40), Is.EqualTo(At(plain, 31, 40)), "Above the tail nothing changes.");
            Assert.That(At(split, 31, 48), Is.EqualTo(Bare), "It opens at the root,");
            Assert.That(At(split, 31, 58), Is.EqualTo(Bare), "and all the way down,");
            Assert.That(At(split, 28, 58), Is.EqualTo(Bare), "wider.");
            Assert.That(At(split, 28, 49), Is.Not.EqualTo(Bare), "It is narrow above.");
            Assert.That(At(split, 25, 58), Is.Not.EqualTo(Bare), "A flap hangs on the left,");
            Assert.That(At(split, 38, 58), Is.Not.EqualTo(Bare), "and one on the right.");
        });

        // The garment's own hem runs along the slit: every pixel there is from its lowest row.
        for (var y = 48; y < 57; y++)
        {
            var edge = Enumerable.Range(0, 32).Last(x => At(split, x, y) != Bare);
            Assert.That(At(split, edge, y) / Size, Is.EqualTo(27), $"Row {y}.");
        }

        // It is never wider than the body, however wide the box, nor more than twice its own size.
        var wide = Lay(Body(), Box with { Left = 0, Width = Canvas, Top = 0, Height = Canvas });
        for (var i = 0; i < wide.Length; i++)
        {
            if (i / Canvas is >= 34 and < 62)
                Assert.That(wide[i] >= 0, Is.EqualTo(i % Canvas is >= 24 and < 40 && i / Canvas < 48), $"{i % Canvas}, {i / Canvas}");
        }
    }

    /// <summary>One that is only split stays where it is, and one that ends at the tail is made a little longer.</summary>
    [Test]
    public void SplitsWhereItIsPlaced()
    {
        var split = Box with { Stretch = BodyRigStretch.Split };
        var place = new BodyRigPlace { Move = new Vector2i(0, -6) };
        var plain = Lay(Body(), split, place);
        Assert.That(Enumerable.Range(0, Size * Size).All(i => !Cloak[i] || At(plain, 16 + i % Size, 26 + i / Size) == i), Is.True, "It is as drawn.");
        Assert.That(plain.Count(i => i >= 0), Is.EqualTo(Cloak.Count(c => c)), "And nothing more.");

        var tight = Lay(Tailed(), split, new BodyRigPlace { Move = new Vector2i(0, -10) });
        var last = Enumerable.Range(0, Canvas).Last(y => At(tight, 25, y) != Bare);
        Assert.That(last, Is.EqualTo(54).Within(1), "It ends seven rows under the root, not two.");
        Assert.That(At(tight, 31, 52), Is.EqualTo(Bare), "So that there is something to split.");
        Assert.That(Lay(Tailed(), split, new BodyRigPlace { Move = new Vector2i(0, -16) }).Any(i => i >= 0), Is.True, "One that ends over the tail is whole.");
        Assert.That(Lay(Tailed(), split, new BodyRigPlace { Move = new Vector2i(0, -16) }).Count(i => i >= 0), Is.EqualTo(plain.Count(i => i >= 0)), "One that ends over the tail is whole.");

        // Flipped, its left is on the right.
        var flipped = Lay(Body(), split, place with { Flip = true });
        Assert.That(At(flipped, 16 + 25, 26 + 10), Is.EqualTo(10 * Size + 6), "Placed.");
        Assert.That(At(Lay(Body(), Box, place with { Flip = true }), 24, 40) % Size, Is.GreaterThan(16), "Draped.");
    }

    [Test]
    public void TheRootCanBeMoved()
    {
        var moved = Lay(Tailed(), Box with { RootX = 27, RootY = 50 });
        Assert.That(At(moved, 27, 52), Is.EqualTo(Bare), "It is split there.");
        Assert.That(At(moved, 31, 48), Is.Not.EqualTo(Bare), "Not where the tail is.");
        Assert.That(At(Lay(Body(), Box with { RootX = 27, RootY = 50 }), 27, 52), Is.EqualTo(Bare), "Without a tail too.");
        Assert.That(Lay(Tailed(), Box with { RootX = 5, RootY = 5 }), Is.EqualTo(Lay(Body(), Box)), "Off the cloak it does nothing.");
    }

    [Test]
    public void TellsCloaksByTheirArt()
    {
        var human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
        bool Hangs(int from, int to) => BodyRigDrape.Hangs(human, i => i / Size >= from && i / Size < to);
        Assert.That(Hangs(0, 32), Is.True, "It covers all of the back.");
        Assert.That(Hangs(8, 26), Is.True, "A cloak.");
        Assert.That(Hangs(8, 13), Is.False, "A scarf or a mantle.");
        Assert.That(Hangs(20, 32), Is.False, "A skirt.");
    }
}
