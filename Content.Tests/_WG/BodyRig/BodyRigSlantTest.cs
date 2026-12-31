using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Art turned by half a quarter as pixels: what runs diagonally is a solid line then.</summary>
[TestFixture]
[TestOf(typeof(BodyRigSlant))]
public sealed class BodyRigSlantTest
{
    private const int Size = 32;

    private static byte[] Art(IEnumerable<(int X, int Y)> pixels)
    {
        var art = new byte[Size * Size * 4];
        foreach (var (x, y) in pixels)
        {
            new byte[] { (byte) (x * 7), (byte) (y * 7), 9, 255 }.CopyTo(art, (y * Size + x) * 4);
        }

        return art;
    }

    /// <summary>The pixels of the art once it is turned.</summary>
    private static List<(int X, int Y)> Turned(byte[] art)
    {
        var before = (byte[]) art.Clone();
        var size = BodyRigSlant.SizeOf(new[] { art }, Size);
        var map = BodyRigSlant.Map(art, Size, size);
        var turned = BodyRigSlant.Paint(art, map);
        Assert.That(art, Is.EqualTo(before), "The art itself stays.");
        for (var i = 0; i < map.Length; i++)
        {
            Assert.That(turned.AsSpan(i * 4, 4).ToArray(), Is.EqualTo(map[i] >= 0 ? art.AsSpan(map[i] * 4, 4).ToArray() : new byte[4]), "Every pixel is one of the art's.");
        }

        return Enumerable.Range(0, map.Length).Where(i => map[i] >= 0).Select(i => (i % size - size / 2, i / size - size / 2)).ToList();
    }

    [Test]
    public void KnowsHalfQuarters()
    {
        Assert.That(new[] { 45, 135, 225, 315, -45, -135 }, Is.All.Matches<int>(BodyRigSlant.Is), "Those are.");
        Assert.That(new[] { 0, 90, 180, 270, -90, 30, 44, 60 }, Has.None.Matches<int>(BodyRigSlant.Is), "Those aren't.");
    }

    /// <summary>A line of pixels that only touch at their corners is one solid line, wherever it is, with nothing beside it.</summary>
    [Test]
    public void DiagonalLinesAreSolid([Values] bool rises, [Range(-6, 6)] int beside)
    {
        const int length = 9;
        var line = Enumerable.Range(0, length).Select(i => (X: 11 + i + beside, Y: rises ? 20 - i : 12 + i)).ToList();
        var turned = Turned(Art(line));
        // One that rises to the right is level once it is turned, and one that falls upright.
        var (along, across) = rises ? (turned.Select(at => at.X).ToList(), turned.Select(at => at.Y).ToList()) : (turned.Select(at => at.Y).ToList(), turned.Select(at => at.X).ToList());
        Assert.That(across.Distinct().Count(), Is.EqualTo(1), "It is one pixel wide.");
        Assert.That(along.Max() - along.Min() + 1, Is.EqualTo(turned.Count), "It has no holes.");
        Assert.That(turned, Has.Count.EqualTo(length * Math.Sqrt(2)).Within(1.5), "It is as long as it was.");
    }

    /// <summary>A small sword on a diagonal has a solid crossguard over a solid blade.</summary>
    [Test]
    public void SwordsAreSolid()
    {
        var blade = Enumerable.Range(6, 18).SelectMany(i => new[] { (i, i), (i + 1, i) });
        var guard = Enumerable.Range(-4, 9).Select(i => (10 + i, 10 - i));
        var turned = Turned(Art(blade.Concat(guard).Distinct())).ToHashSet();
        var top = turned.Min(at => at.Y);
        var row = turned.GroupBy(at => at.Y).MaxBy(row => row.Count())!;
        Assert.That(row.Max(at => at.X) - row.Min(at => at.X) + 1, Is.EqualTo(row.Count()), "The guard has no holes.");
        Assert.That(row.Count(), Is.EqualTo(9 * Math.Sqrt(2)).Within(1.5), "It is as wide as it was.");
        for (var y = top; y <= turned.Max(at => at.Y); y++)
        {
            Assert.That(turned.Any(at => at.Y == y && Math.Abs(at.X) <= 1), Is.True, $"The blade has no holes. Row {y}.");
        }

        Assert.That(turned.Where(at => Math.Abs(at.X) > 1).Select(at => at.Y).Distinct().Count(), Is.EqualTo(1), "There are no specks beside it.");
    }

    /// <summary>What hangs together by its edges, as a gun does, has each pixel that is in the middle of the turned one.</summary>
    [Test]
    public void SolidArtIsOnlyTurned()
    {
        var gun = Enumerable.Range(0, 14 * 4).Select(i => (X: 9 + i % 14, Y: 14 + i / 14)).Concat(Enumerable.Range(0, 6).Select(i => (X: 12 + i % 2, Y: 18 + i / 2))).ToHashSet();
        var turned = Turned(Art(gun)).ToHashSet();
        var expected = new HashSet<(int, int)>();
        for (var y = -30; y < 30; y++)
        {
            for (var x = -30; x < 30; x++)
            {
                var at = BodyRigPose.Turned(new System.Numerics.Vector2(x + 0.5f, y + 0.5f), -BodyRigSlant.Turn);
                if (gun.Contains(((int) MathF.Floor(at.X + Size / 2f), (int) MathF.Floor(at.Y + Size / 2f))))
                    expected.Add((x, y));
            }
        }

        Assert.That(turned, Is.EquivalentTo(expected), "Nothing is added and nothing left out.");
    }
}
