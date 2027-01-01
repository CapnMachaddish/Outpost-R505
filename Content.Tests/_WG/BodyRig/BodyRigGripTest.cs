using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Gaps that a human's hands leave in the art of weapons are closed from both sides, and nothing else is.</summary>
[TestFixture]
[TestOf(typeof(BodyRigGrip))]
public sealed class BodyRigGripTest
{
    private const int Size = BodyRigRules.FrameSize;
    private const int South = 0;

    private BodyRigHuman _human = default!;
    private (int X, int Y) _hand;

    [OneTimeSetUp]
    public void LoadHuman()
    {
        _human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
        var hand = Enumerable.Range(0, Size * Size).Where(i => _human.Shown[South][i] == (int) BodyRigWear.RHand - 1).ToList();
        _hand = ((int) hand.Average(i => i % Size), (int) hand.Average(i => i / Size));
    }

    /// <summary>Art of blocks, each of its own colour.</summary>
    private static byte[] Art(int size, params (int Left, int Top, int Width, int Height, byte Red)[] blocks)
    {
        var art = new byte[size * size * 4];
        foreach (var (left, top, width, height, red) in blocks)
        {
            for (var i = 0; i < width * height; i++)
            {
                new byte[] { red, 0, 0, 255 }.CopyTo(art, ((top + i / width) * size + left + i % width) * 4);
            }
        }

        return art;
    }

    [Test]
    public void ClosesTheGapOfAHand([Values(32, 48)] int size)
    {
        // A handle two pixels thick on both sides of the hand, or in larger art around the same place.
        var edge = (size - Size) / 2;
        var (x, y) = (_hand.X + edge, _hand.Y + edge);
        var art = Art(size, (x - 5, y, 4, 2, 10), (x + 2, y, 8, 2, 20));
        var closed = BodyRigGrip.Close(_human, South, art, size)!.Value;
        Assert.That(closed.Added.Count(added => added), Is.EqualTo(6), "Three across, two thick.");
        for (var i = 0; i < size * size; i++)
        {
            if (art[i * 4 + 3] > 0)
                Assert.That((closed.Art[i * 4], closed.Added[i]), Is.EqualTo((art[i * 4], false)), "Its own pixels stay.");
            else if (!closed.Added[i])
                Assert.That(closed.Art[i * 4 + 3], Is.Zero, "Nothing else is drawn.");
        }

        Assert.That(closed.Art[(y * size + x - 1) * 4], Is.EqualTo(10), "The left of it goes on from the left,");
        Assert.That(closed.Art[(y * size + x + 1) * 4], Is.EqualTo(20), "the right from the right.");
    }

    [Test]
    public void LeavesOtherGaps()
    {
        var (x, y) = _hand;
        Assert.That(BodyRigGrip.Close(_human, South, new byte[Size * Size * 4], Size), Is.Null, "There is nothing.");
        Assert.That(BodyRigGrip.Close(_human, South, Art(Size, (2, y, 10, 2, 10)), Size), Is.Null, "It is whole.");
        Assert.That(BodyRigGrip.Close(_human, South, Art(Size, (2, 1, 4, 2, 10), (9, 1, 4, 2, 20)), Size), Is.Null, "No hand is there.");
        Assert.That(BodyRigGrip.Close(_human, South, Art(Size, (Math.Max(0, x - 6), y, 2, 2, 10), (x + 6, y, 8, 2, 20)), Size), Is.Null, "It is too long.");
    }

    /// <summary>
    /// What an arm covered between two halves is closed, though a sling joins them. A far side in pieces is the near one
    /// mirrored, where the pieces are, and from behind it stays in pieces.
    /// </summary>
    [Test]
    public void WeaponsAreMadeWhole()
    {
        const int east = 2;
        const int west = 3;
        var arm = Enumerable.Range(0, Size * Size).Where(i => _human.Shown[South][i] == (int) BodyRigWear.RArm - 1).ToList();
        var (x, y) = ((int) arm.Average(i => i % Size), (int) arm.Average(i => i / Size));
        // A sling goes around under the arm.
        var art = Art(Size, (0, y - 2, x - 1, 4, 10), (x + 2, y - 2, 10, 4, 20), (0, y + 2, 1, 6, 30), (0, y + 8, x + 3, 1, 30), (x + 2, y + 2, 1, 6, 30));
        Assert.That(BodyRigGrip.Close(_human, South, art, Size), Is.Null, "It hangs together.");
        var whole = BodyRigGrip.Whole(_human, South, art, null, Size)!.Value;
        Assert.That(whole.Added.Count(added => added), Is.EqualTo(12), "Three across, four thick.");
        Assert.That(Enumerable.Range(0, Size * Size).All(i => art[i * 4 + 3] == 0 || whole.Art[i * 4] == art[i * 4]), Is.True, "Its own pixels stay.");
        Assert.That(BodyRigGrip.Whole(_human, South, Art(Size, (0, 1, 8, 4, 10), (11, 1, 8, 4, 20)), null, Size), Is.Null, "No arm is there.");

        // Two ends of a rifle, over the head where no hand is, and all of it from the other side, a pixel lower.
        var far = Art(Size, (2, 1, 6, 2, 10), (20, 1, 6, 2, 20));
        var near = Art(Size, (Size - 26, 2, 24, 2, 40));
        var mirrored = BodyRigGrip.Whole(_human, west, far, near, Size)!.Value.Art;
        Assert.That(Enumerable.Range(0, Size * Size).Where(i => mirrored[i * 4 + 3] > 0), Is.EquivalentTo(Enumerable.Range(0, 48).Select(i => (1 + i / 24) * Size + 2 + i % 24)), "It is where its ends are.");
        Assert.That(mirrored[(Size + 10) * 4], Is.EqualTo(40), "It is the near side's.");
        Assert.That(BodyRigGrip.Whole(_human, east, far, far, Size), Is.Null, "The other side is in pieces too.");
        Assert.That(BodyRigGrip.Whole(_human, 1, far, near, Size), Is.Null, "From behind a body is between them.");
    }

    /// <summary>An item is gripped where the hand of its art is, between the hands if it is held in both, and nowhere without one.</summary>
    [Test]
    public void FindsTheGrip()
    {
        var middle = new Vector2(Size / 2f, Size / 2f);
        List<Vector2> Bar(int left, int top, int width) => Enumerable.Range(left, width).Select(x => new Vector2(x + 0.5f, top + 0.5f) - middle).ToList();
        var (x, y) = _hand;
        var held = BodyRigGrip.Point(_human, South, false, false, Bar(x - 2, y, 14))!.Value + middle;
        Assert.That((held - new Vector2(x + 0.5f, y + 0.5f)).Length(), Is.LessThan(1.5f), "It is under the hand, not in the middle of the sword.");
        Assert.That(BodyRigGrip.Point(_human, South, true, false, Bar(x - 2, y, 5)), Is.Null, "The other hand has nothing.");
        Assert.That(BodyRigGrip.Point(_human, South, false, false, Bar(12, 0, 8)), Is.Null, "It is over the head.");

        // Hands are alike on both sides from the front.
        var both = BodyRigGrip.Point(_human, South, false, true, Bar(0, y, Size))!.Value + middle;
        Assert.That(both.X, Is.EqualTo(Size / 2f).Within(1.5f), "Between the hands.");
        Assert.That(BodyRigGrip.Point(_human, South, true, true, Bar(x - 2, y, 5)), Is.EqualTo(BodyRigGrip.Point(_human, South, false, false, Bar(x - 2, y, 5))), "By the one hand that is on it.");

        Assert.That(BodyRigGrip.OnlyHand(_human, South, Bar(0, y, Size)), Is.Null, "Both are on it.");
        Assert.That(BodyRigGrip.OnlyHand(_human, South, Bar(x - 2, y, 5)), Is.EqualTo(BodyRigSide.Right), "One is.");
        Assert.That(BodyRigGrip.OnlyHand(_human, South, Bar(12, 0, 8)), Is.Null, "None is.");

        // From the side one hand is behind the body, and still where it is.
        foreach (var facing in new[] { 2, 3 })
        {
            Assert.That(BodyRigGrip.Point(_human, facing, false, false, Bar(0, y, Size)), Is.Not.Null, "The right hand.");
            Assert.That(BodyRigGrip.Point(_human, facing, true, false, Bar(0, y, Size)), Is.Not.Null, "The left hand.");
        }
    }

    [Test]
    public void FindsTheLongSide()
    {
        double Axis(params (int X, int Y)[] points) => BodyRigGrip.Axis(new List<Vector2>(points.Select(point => new Vector2(point.X, point.Y))));
        Assert.That(Axis((0, 0), (5, 0), (9, 0)), Is.Zero.Within(0.01), "Level.");
        Assert.That(Axis((0, 0), (5, 5), (9, 9)), Is.EqualTo(45).Within(0.01), "Down to the right.");
        Assert.That(Axis((0, 9), (5, 4), (9, 0)), Is.EqualTo(-45).Within(0.01), "Up to the right.");
        Assert.That(Axis((3, 0), (3, 4), (3, 9)), Is.EqualTo(-90).Within(0.01), "Upright.");
        Assert.That(Axis(), Is.Zero, "Nothing.");
    }

    /// <summary>Only what is clearly long has a way to lie, whatever sticks out of it.</summary>
    [Test]
    public void OnlyLongItemsHaveALongSide()
    {
        List<Vector2> Block(int left, int top, int width, int height) => Enumerable.Range(0, width * height).Select(i => new Vector2(left + i % width, top + i / width)).ToList();
        double Long(List<Vector2> points) => BodyRigGrip.LongAxis(points.Select(point => BodyRigPose.Turned(point, 40)).ToList());
        Assert.That(Long(Block(0, 0, 16, 3)), Is.EqualTo(40).Within(1), "A sword.");
        Assert.That(Long(Block(0, 0, 16, 2).Concat(Block(12, -4, 3, 10)).ToList()), Is.EqualTo(40).Within(5), "An axe, for all its head: a diagonal is near enough.");
        Assert.That(Long(Block(0, 0, 9, 9)), Is.Zero, "A box.");
        Assert.That(Long(Block(0, 0, 10, 8)), Is.Zero, "One that is hardly longer than wide.");
        Assert.That(BodyRigGrip.LongAxis(new List<Vector2>()), Is.Zero, "Nothing.");
    }

    /// <summary>A gun lies the way its barrel does, whatever its grip and its stock weigh.</summary>
    [Test]
    public void GunsLieAsTheirBarrels()
    {
        // A pistol drawn on a diagonal, with a grip square to the barrel at its end.
        var pistol = new List<Vector2>();
        for (var i = 0; i < 8; i++)
        {
            pistol.Add(new Vector2(i, i));
            pistol.Add(new Vector2(i + 1, i));
        }

        for (var i = 1; i < 6; i++)
        {
            pistol.Add(new Vector2(-i, i));
            pistol.Add(new Vector2(1 - i, i));
        }

        Assert.That(BodyRigGrip.Axis(pistol), Is.Not.EqualTo(45).Within(5), "Its pixels spread another way.");
        Assert.That(BodyRigGrip.LongAxis(pistol), Is.EqualTo(45), "It lies as its barrel does.");

        // A rifle drawn level, with a stock that hangs down at one end and a sight at the other.
        List<Vector2> Block(int left, int top, int width, int height) => Enumerable.Range(0, width * height).Select(i => new Vector2(left + i % width, top + i / width)).ToList();
        var rifle = Block(0, 0, 22, 3).Concat(Block(0, 3, 5, 6)).Concat(Block(18, -2, 2, 2)).ToList();
        Assert.That(BodyRigGrip.Axis(rifle), Is.Not.EqualTo(0).Within(5), "Its pixels spread another way.");
        Assert.That(BodyRigGrip.LongAxis(rifle, true), Is.Zero, "It is level.");

        // What is drawn at neither stays at its own angle, and what is upright isn't laid on a diagonal.
        var staff = Block(0, 0, 20, 2).Select(point => BodyRigPose.Turned(point, 23)).ToList();
        Assert.That(BodyRigGrip.LongAxis(staff), Is.EqualTo(23).Within(1), "A staff.");
        Assert.That(Math.Abs(BodyRigGrip.LongAxis(Block(0, 0, 3, 12))), Is.EqualTo(90), "Upright.");
    }

    [Test]
    public void CasesHaveTheirHandleOnTop()
    {
        Assert.That(BodyRigGrip.Handle(new Vector2(-6, 2), new Vector2(4, 10)), Is.EqualTo(new Vector2(-1, 3)), "A pixel into the middle of the top.");
        Assert.That(BodyRigGrip.Handle(new Vector2(0, 2), new Vector2(1, 2.5f)).Y, Is.EqualTo(2.5f), "Never below it.");
    }
}
