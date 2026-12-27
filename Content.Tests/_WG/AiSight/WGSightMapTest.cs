using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.AiSight;
using Content.Shared._WG.AiSight;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Tests._WG.AiSight;

/// <summary>What the eyes of a ship see, without a game: walls, facing, quiet rooms, and what a client is told again.</summary>
[TestFixture]
[TestOf(typeof(WGSightMap))]
public sealed class WGSightMapTest
{
    private static readonly EntityUid Camera = new(1);
    private static readonly EntityUid Machine = new(2);

    private readonly HashSet<Vector2i> _walls = new();

    [SetUp]
    public void Setup() => _walls.Clear();

    [Test]
    public void CameraSeesTheSquareItAlwaysHas()
    {
        var map = Map();
        map.SetEye(Camera, Vector2i.Zero, 7.5f, Vector2i.Zero, true);
        Settle(map);

        Assert.That(map.IsFull(new Vector2i(-8, -8)), Is.True);
        Assert.That(map.IsFull(new Vector2i(7, 7)), Is.True);
        Assert.That(map.IsFull(new Vector2i(8, 0)), Is.False);
        Assert.That(map.IsShape(Vector2i.Zero), Is.False, "A camera counts as a machine.");
    }

    [Test]
    public void WallStopsSightUntilItIsGone()
    {
        for (var y = -8; y <= 8; y++)
            _walls.Add(new Vector2i(2, y));

        var map = Map();
        map.SetEye(Machine, Vector2i.Zero, 5f, Vector2i.Zero, false);
        Settle(map);
        Assert.That(map.IsShape(new Vector2i(1, 0)), Is.True);
        Assert.That(map.IsShape(new Vector2i(3, 0)), Is.False, "A machine sees through a wall.");

        _walls.Clear();
        map.Recheck(Vector2i.Zero);
        Settle(map);
        Assert.That(map.IsShape(new Vector2i(3, 0)), Is.True, "A wall that is gone still stops sight.");
    }

    [Test]
    public void EyeInFrontSeesNothingBehind()
    {
        var map = Map();
        map.SetEye(Machine, Vector2i.Zero, 3f, Vector2i.Down, false);
        Settle(map);

        Assert.That(map.IsShape(new Vector2i(0, -3)), Is.True);
        Assert.That(map.IsShape(new Vector2i(2, -2)), Is.True);
        Assert.That(map.IsShape(new Vector2i(2, -1)), Is.False, "It sees wider than a quarter turn.");
        Assert.That(map.IsShape(new Vector2i(0, 1)), Is.False, "It sees behind itself.");
    }

    [Test]
    public void QuietRoomHidesFromMachinesAndNotFromCameras()
    {
        var map = Map();
        map.SetEye(Camera, new Vector2i(20, 0), 7.5f, Vector2i.Zero, true);
        map.SetEye(Machine, Vector2i.Zero, 3f, Vector2i.Zero, false);
        Settle(map);
        Assert.That(map.IsShape(new Vector2i(1, 0)), Is.True);

        map.SetQuiet(new HashSet<Vector2i> { new(1, 0), new(20, 1) });
        Settle(map);
        Assert.That(map.IsShape(new Vector2i(1, 0)), Is.False, "A machine outside looks into a quiet room.");
        Assert.That(map.IsShape(new Vector2i(-1, 0)), Is.True);
        Assert.That(map.IsFull(new Vector2i(20, 1)), Is.True);

        map.SetQuiet(new HashSet<Vector2i> { Vector2i.Zero });
        Settle(map);
        Assert.That(map.IsShape(new Vector2i(-1, 0)), Is.False, "A machine in a quiet room looks out of it.");
    }

    [Test]
    public void ClosedEyeSeesNothingAndIsToldOnce()
    {
        var map = Map();
        map.SetEye(Machine, new Vector2i(4, 4), 1f, Vector2i.Zero, false);
        Settle(map);
        var told = new List<WGAiSightChunk>();
        map.TakeChanged(told);
        Assert.That(told, Has.Count.EqualTo(1));
        Assert.That(told[0].Shape & WGAiSightUnits.Bit(new Vector2i(4, 5)), Is.Not.Zero);

        // Nothing new, nothing told.
        told.Clear();
        map.SetEye(Machine, new Vector2i(4, 4), 1f, Vector2i.Zero, false);
        Settle(map);
        map.TakeChanged(told);
        Assert.That(told, Is.Empty);

        map.RemoveEye(Machine);
        Assert.That(map.IsShape(new Vector2i(4, 5)), Is.False);
        map.TakeChanged(told);
        Assert.That(told.Single().Shape, Is.Zero);
    }

    [Test]
    public void NearestEyeKeepsItsGlowUntilAnotherIsClearlyNearer()
    {
        var map = Map();
        map.SetEye(Camera, Vector2i.Zero, 7.5f, Vector2i.Zero, true);
        map.SetEye(Machine, new Vector2i(2, 0), 1f, Vector2i.Zero, false);
        Settle(map);

        Assert.That(map.Nearest(new Vector2(0.5f, 0.5f), 6f), Is.EqualTo(Camera));
        Assert.That(map.Nearest(new Vector2(1.6f, 0.5f), 6f, Camera), Is.EqualTo(Camera));
        Assert.That(map.Nearest(new Vector2(2.5f, 0.5f), 6f, Camera), Is.EqualTo(Machine));
        Assert.That(map.Nearest(new Vector2(30f, 0.5f), 6f), Is.Null);
    }

    private WGSightMap Map()
    {
        return new WGSightMap(chunk =>
        {
            var bits = 0UL;
            foreach (var wall in _walls.Where(wall => WGSightMap.Chunk(wall) == chunk))
                bits |= WGAiSightUnits.Bit(wall - chunk * WGAiSightUnits.ChunkSize);
            return bits;
        });
    }

    private static void Settle(WGSightMap map)
    {
        while (!map.Settled)
            map.Work(100);
    }
}
