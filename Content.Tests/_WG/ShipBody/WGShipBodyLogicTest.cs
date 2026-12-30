using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client._WG.ShipBody;
using Content.Shared._WG.ShipBody;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Tests._WG.ShipBody;

/// <summary>The parts of a ship's body language that need no game: the flash limit, the budget and reading a score.</summary>
[TestFixture]
public sealed class WGShipBodyLogicTest
{
    private const double Frame = 1.0 / 60.0;

    /// <summary>However wildly a lamp is asked to flash, it falls at most twice a second and never below its floor.</summary>
    [Test]
    public void NothingFlashesFast()
    {
        var random = new Random(7);
        var guard = WGFlashGuard.ForLamp();
        var falls = new List<double>();
        var peak = 1f;
        var down = false;
        var trough = 1f;
        for (var now = 0.0; now < 60.0; now += Frame)
        {
            var level = guard.Step((float) random.NextDouble() * 2f, now, 8f * (float) Frame);
            Assert.That(level, Is.InRange(WGFlashGuard.LampFloor, WGFlashGuard.LampCeiling));
            if (down)
            {
                trough = MathF.Min(trough, level);
                if (level <= trough + WGFlashGuard.Notice)
                    continue;

                down = false;
                peak = level;
            }
            else
            {
                peak = MathF.Max(peak, level);
                if (level >= peak - WGFlashGuard.Notice - 0.001f)
                    continue;

                down = true;
                trough = level;
                falls.Add(now);
            }
        }

        Assert.That(falls, Has.Count.GreaterThan(10), "Precondition: it moved at all.");
        for (var i = 1; i < falls.Count; i++)
        {
            Assert.That(falls[i] - falls[i - 1], Is.GreaterThan(WGFlashGuard.Gap - 2 * Frame), $"It fell twice within half a second at {falls[i]:0.00} s.");
        }
    }

    [Test]
    public void TheGuardComesBackToRest()
    {
        var guard = WGFlashGuard.ForLamp();
        var now = 0.0;
        for (; now < 1.0; now += Frame)
            guard.Step(0.45f, now, 8f * (float) Frame);
        Assert.That(guard.Level, Is.EqualTo(0.45f).Within(0.001f));
        for (; now < 2.0; now += Frame)
            guard.Step(1f, now, 8f * (float) Frame);
        Assert.That(guard.Level, Is.EqualTo(1f).Within(0.0001f));
        Assert.That(guard.Settled(now), Is.True);
    }

    [Test]
    public void TheBudgetRefills()
    {
        var budget = new WGGestureBudget();
        var now = TimeSpan.FromSeconds(100);
        for (var i = 0; i < 6; i++)
            Assert.That(budget.TryTake(1, 6, 4f, now), Is.True, $"Gesture {i + 1} was refused.");
        Assert.That(budget.TryTake(1, 6, 4f, now), Is.False, "A seventh at once was allowed.");
        Assert.That(budget.TryTake(1, 6, 4f, now + TimeSpan.FromSeconds(3.9)), Is.False);
        Assert.That(budget.TryTake(1, 6, 4f, now + TimeSpan.FromSeconds(4.1)), Is.True);
        Assert.That(budget.TryTake(2, 6, 4f, now + TimeSpan.FromSeconds(8.2)), Is.False, "One that costs two went for one.");
    }

    [Test]
    public void AScoreIsReadBetweenItsKeys()
    {
        var track = new WGGestureTrack
        {
            Part = WGGesturePart.Lamps,
            Keys = new List<Vector2> { new(0f, 1f), new(0.2f, 0.5f), new(0.4f, 1f) },
            Repeat = 2,
            Every = 1f,
        };
        Assert.That(WGGestureScore.Sample(track, -1f, 1f), Is.EqualTo(1f));
        Assert.That(WGGestureScore.Sample(track, 0.1f, 1f), Is.EqualTo(0.75f).Within(0.001f));
        Assert.That(WGGestureScore.Sample(track, 0.7f, 1f), Is.EqualTo(1f));
        Assert.That(WGGestureScore.Sample(track, 1.2f, 1f), Is.EqualTo(0.5f).Within(0.001f), "The repeat is missing.");
        Assert.That(WGGestureScore.Sample(track, 9f, 1f), Is.EqualTo(1f));
        Assert.That(WGGestureScore.Beats(track), Is.EqualTo(new[] { 0f, 1f }), "Two dips are two knocks.");
    }

    /// <summary>A performance lasts until the last part had its turn: ten doors with one lamp, and the far end of a long ship.</summary>
    [Test]
    public void ThePlayWaitsForItsLastPart()
    {
        var laugh = new WGShipGesturePrototype
        {
            Length = 1.8f,
            Tracks = new List<WGGestureTrack>
            {
                new() { Part = WGGesturePart.Shiver, Order = WGGestureOrder.Turns, Step = 0.2f },
                new() { Part = WGGesturePart.Lamps, Order = WGGestureOrder.Turns, Step = 0.05f },
            },
        };
        var msg = new WGShipGestureEvent { Lamps = new List<NetEntity> { new(1) }, Doors = new List<NetEntity>() };
        for (var i = 0; i < 10; i++)
            msg.Doors.Add(new NetEntity(i + 2));
        Assert.That(WGGestureScore.LongestWait(laugh, msg, default), Is.GreaterThanOrEqualTo(1.8f));

        var waking = new WGShipGesturePrototype
        {
            Reach = WGGestureReach.Ship,
            Length = 7f,
            Tracks = new List<WGGestureTrack> { new() { Part = WGGesturePart.Lamps, Order = WGGestureOrder.Outward, Step = 0.15f } },
        };
        Assert.That(WGGestureScore.LongestWait(waking, new WGShipGestureEvent(), new Box2(-10f, 0f, 10f, 150f)), Is.GreaterThanOrEqualTo(22.5f));
    }

    /// <summary>A nod is shorter than a slow fade, and still fades to its end.</summary>
    [Test]
    public void AShortGestureFadesToItsEnd()
    {
        var nod = new WGShipGesturePrototype { Length = 1.2f };
        Assert.That(new WGShipPlay { Gesture = nod, Age = 1.3f }.Over, Is.True);
        Assert.That(new WGShipPlay { Gesture = nod, Age = 1.3f, Slow = true }.Over, Is.False);
        Assert.That(new WGShipPlay { Gesture = nod, Age = WGGestureScore.SlowFade, Slow = true }.Over, Is.True);
    }

    /// <summary>Slow fades turn two dips into one.</summary>
    [Test]
    public void SlowFadesDipOnce()
    {
        var track = new WGGestureTrack
        {
            Part = WGGesturePart.Lamps,
            Keys = new List<Vector2> { new(0f, 1f), new(0.2f, 0.45f), new(0.4f, 1f), new(0.8f, 1f), new(1f, 0.6f), new(1.2f, 1f) },
        };
        var turns = 0;
        var falling = false;
        var before = 1f;
        for (var time = 0f; time < 2f; time += 0.02f)
        {
            var level = WGGestureScore.SampleSlow(track, time, 1f);
            if (level < before - 0.0001f && !falling)
                turns++;
            falling = level < before - 0.0001f || falling && level <= before;
            before = level;
        }

        Assert.That(turns, Is.EqualTo(1));
        Assert.That(before, Is.EqualTo(1f));
    }
}
