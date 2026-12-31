using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>The ways between a body's poses: in, out, turned back in between, and quick for one that moves.</summary>
[TestFixture]
[TestOf(typeof(BodyRigFlow))]
public sealed class BodyRigFlowTest
{
    /// <summary>A dog's: it rears up, sits, and lies down to roll over.</summary>
    private static readonly BodyRigAnimation[] Dog =
    {
        Pose(-1, BodyRigPlay.Hold, 90, 70, 60, 60, 60, 60, 80, 400),
        Pose(-1, BodyRigPlay.Hold, 110, 90, 90, 120),
        Pose(-1, BodyRigPlay.Hold, 110, 90, 90, 10000),
        Pose(2, BodyRigPlay.Hold, 100, 80, 80, 100, 120),
    };

    /// <summary>Four deep, with some of one frame, some that end and one that starts over, listed in any order.</summary>
    private static readonly BodyRigAnimation[] Deep =
    {
        Pose(3, BodyRigPlay.Hold, 40, 40, 40),
        Pose(-1, BodyRigPlay.Hold, 100, 200, 50),
        Pose(0, BodyRigPlay.Hold, 300),
        Pose(1, BodyRigPlay.Hold, 60, 60, 60, 60, 60, 60, 60, 60),
        Pose(3, BodyRigPlay.Once, 100, 100, 100),
        Pose(-1, BodyRigPlay.Once, 50, 50),
        Pose(1, BodyRigPlay.Hold, 500),
        Pose(2, BodyRigPlay.Loop, 100, 100, 100),
    };

    private static IEnumerable<TestCaseData> Trees => new[]
    {
        new TestCaseData((object) Dog).SetArgDisplayNames("Dog"),
        new TestCaseData((object) Deep).SetArgDisplayNames("Deep"),
    };

    private static BodyRigAnimation Pose(int from, BodyRigPlay play, params int[] times)
    {
        return new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, From = from, Play = play, Frames = times.Select(time => new BodyRigFrame { Time = time }).ToList() };
    }

    private static List<BodyRigNode> Nodes(BodyRigAnimation[] poses)
    {
        return poses.Select(BodyRigNode.Of).ToList();
    }

    /// <summary>The pose and the frame a point shows; the standing body is one frame of none.</summary>
    private static (int Pose, int Frame) Shown(BodyRigAnimation[] poses, BodyRigPoint at)
    {
        if (at.Pose < 0)
            return (-1, 0);

        var frame = poses[at.Pose].FrameAt(at.Time);
        return (at.Pose, frame < 0 ? poses[at.Pose].Frames.Count - 1 : frame);
    }

    /// <summary>Whether one frame comes right after or before another. One that starts over is come to and left at any of its frames.</summary>
    private static bool Meet(BodyRigAnimation[] poses, (int Pose, int Frame) a, (int Pose, int Frame) b)
    {
        if (a.Pose == b.Pose)
            return Math.Abs(a.Frame - b.Frame) <= 1 || a.Pose >= 0 && poses[a.Pose].Play == BodyRigPlay.Loop;

        return Follows(a, b) || Follows(b, a);

        bool Follows((int Pose, int Frame) child, (int Pose, int Frame) parent)
        {
            if (child.Pose < 0 || poses[child.Pose].From != parent.Pose)
                return false;

            var ends = parent.Pose < 0 || parent.Frame == poses[parent.Pose].Frames.Count - 1 || poses[parent.Pose].Play == BodyRigPlay.Loop;
            var begins = child.Frame == 0 || poses[child.Pose].Play == BodyRigPlay.Loop
                || poses[child.Pose].Play == BodyRigPlay.Once && child.Frame == poses[child.Pose].Frames.Count - 1;
            return ends && begins;
        }
    }

    /// <summary>Goes along a way in small steps, and checks that it never leaves a frame out.</summary>
    private static BodyRigPoint Walk(BodyRigAnimation[] poses, BodyRigPoint from, BodyRigWay way, double time, string what)
    {
        const double step = 1;
        var before = Shown(poses, from);
        var at = from;
        for (var gone = 0.0; gone <= time; gone += step)
        {
            at = way.At(gone, out _);
            var now = Shown(poses, at);
            if (now != before && !Meet(poses, before, now))
                Assert.Fail($"{what}: from {before} to {now} after {gone} ms.");

            before = now;
        }

        return at;
    }

    [Test]
    [TestCaseSource(nameof(Trees))]
    public void EveryPoseLeadsToEveryOther(BodyRigAnimation[] poses)
    {
        var nodes = Nodes(poses);
        for (var from = -1; from < poses.Length; from++)
        {
            // None is held that ends.
            if (from >= 0 && poses[from].Play == BodyRigPlay.Once)
                continue;

            for (var goal = -1; goal < poses.Length; goal++)
            {
                foreach (var hurries in new[] { false, true })
                {
                    var rest = BodyRigFlow.Rest(nodes, from);
                    var way = BodyRigFlow.To(nodes, rest, goal, hurries);
                    var what = $"{from} to {goal}, {(hurries ? "quickly" : "slowly")}";
                    Walk(poses, rest, way, way.Length + 1, what);
                    var at = way.At(way.Length, out var arrived);
                    Assert.That(arrived, Is.True, $"{what}: it gets there.");
                    var ends = goal >= 0 && poses[goal].Play == BodyRigPlay.Once;
                    Assert.That(at.Pose, Is.EqualTo(ends ? poses[goal].From : goal), $"{what}: it is there, or back once it is over.");
                    if (hurries)
                        Assert.That(way.Length, Is.LessThanOrEqualTo(BodyRigFlow.HurryTime + (ends ? poses[goal].Length : 0) + 0.001), $"{what}: it is quick.");
                }
            }
        }
    }

    /// <summary>Pressed at any moment, any number of times, moving or not, it goes on from where it is.</summary>
    [Test]
    [TestCaseSource(nameof(Trees))]
    public void PressesNeverJump(BodyRigAnimation[] poses)
    {
        var nodes = Nodes(poses);
        var random = new Random(1563);
        var at = BodyRigPoint.Standing;
        for (var press = 0; press < 2000; press++)
        {
            var goal = random.Next(-1, poses.Length);
            var hurries = random.Next(3) == 0;
            var way = BodyRigFlow.To(nodes, at, goal, hurries);
            // Sometimes right away, sometimes on the way, sometimes long after.
            var time = random.Next(4) switch
            {
                0 => 0,
                1 => way.Length * random.NextDouble() * 0.1,
                2 => way.Length * random.NextDouble(),
                _ => way.Length + random.Next(500),
            };
            at = Walk(poses, at, way, time, $"Press {press} for {goal}");
        }
    }

    /// <summary>The way out is the frames of the way in backwards, and faster.</summary>
    [Test]
    public void OutIsInBackwards()
    {
        var nodes = Nodes(Dog);
        var into = BodyRigFlow.To(nodes, BodyRigPoint.Standing, 0, false);
        var away = BodyRigFlow.To(nodes, BodyRigFlow.Rest(nodes, 0), -1, false);
        Assert.That(into.Length, Is.EqualTo(480), "All frames but the last, which is held.");
        Assert.That(away.Length, Is.EqualTo(480 / BodyRigFlow.OutPace).Within(0.001), "Faster.");
        Assert.That(Frames(away), Is.EqualTo(Enumerable.Reverse(Frames(into).Take(7))), "The same frames.");

        List<(int, int)> Frames(BodyRigWay way)
        {
            var seen = new List<(int, int)>();
            for (var time = 0.1; time < way.Length; time += 0.5)
            {
                var shown = Shown(Dog, way.At(time, out _));
                if (seen.Count == 0 || seen[^1] != shown)
                    seen.Add(shown);
            }

            return seen;
        }
    }

    /// <summary>From lying down it gets up before it rears, and it lies down before it rolls over.</summary>
    [Test]
    public void WaysGoThroughWhatIsBetween()
    {
        var nodes = Nodes(Dog);
        Assert.That(Poses(BodyRigFlow.To(nodes, BodyRigFlow.Rest(nodes, 3), 0, false)), Is.EqualTo(new[] { 3, 2, -1, 0 }), "Up from its back.");
        Assert.That(Poses(BodyRigFlow.To(nodes, BodyRigPoint.Standing, 3, false)), Is.EqualTo(new[] { 2, 3 }), "Down on its back.");
        Assert.That(Poses(BodyRigFlow.To(nodes, BodyRigFlow.Rest(nodes, 3), 2, false)), Is.EqualTo(new[] { 3 }), "Back on its belly.");

        static List<int> Poses(BodyRigWay way) => way.Legs.Select(leg => leg.Pose).Distinct().ToList();
    }

    /// <summary>A goal changed and changed back at once changes nothing, and one asked for again halfway is as far as it was.</summary>
    [Test]
    public void TurningBackLosesNothing()
    {
        var nodes = Nodes(Dog);
        var way = BodyRigFlow.To(nodes, BodyRigPoint.Standing, 3, false);
        for (var time = 3.0; time < way.Length; time += 7)
        {
            var at = way.At(time, out _);
            var other = BodyRigFlow.To(nodes, at, 0, false).At(0, out _);
            var again = BodyRigFlow.To(nodes, other, 3, false);
            Assert.That(Shown(Dog, other), Is.EqualTo(Shown(Dog, at)), $"After {time} ms it shows what it did.");
            Assert.That(again.Length, Is.EqualTo(way.Length - time).Within(BodyRigFlow.PassTime), $"After {time} ms as much is left.");
        }
    }

    /// <summary>What isn't among the poses, or not a tree, is no way to hang the game.</summary>
    [Test]
    public void OddPosesEnd()
    {
        var round = Nodes(new[] { Pose(1, BodyRigPlay.Hold, 100, 100), Pose(0, BodyRigPlay.Hold, 100, 100), Pose(9, BodyRigPlay.Hold, 100, 100) });
        foreach (var from in new[] { -7, -1, 0, 1, 2, 40 })
        {
            foreach (var goal in new[] { -7, -1, 0, 1, 2, 40 })
            {
                var way = BodyRigFlow.To(round, new BodyRigPoint(from, 50), goal, false);
                way.At(way.Length, out var arrived);
                Assert.That(arrived, Is.True, $"{from} to {goal} ends.");
                Assert.That(way.Length, Is.LessThan(1000), $"{from} to {goal} ends soon.");
            }
        }
    }

    /// <summary>A walk is found by its pose and its gait, and stands in for the other gait.</summary>
    [Test]
    public void OneWalkServesBothGaits()
    {
        var rig = new BodyRigData { Animations = { new BodyRigAnimation { Gait = BodyRigGait.Run }, new BodyRigAnimation { Pose = 3 }, new BodyRigAnimation { Pose = 3, Gait = BodyRigGait.Run } } };
        Assert.That(rig.WalkFor(-1, BodyRigGait.Walk), Is.EqualTo(BodyRigData.WalkOf(-1, BodyRigGait.Run)), "The run is all there is.");
        foreach (var gait in new[] { BodyRigGait.Walk, BodyRigGait.Run })
        {
            var number = rig.WalkFor(3, gait)!.Value;
            Assert.That((BodyRigData.PoseOf(number), BodyRigData.GaitOf(number)), Is.EqualTo((3, gait)), "Both are there.");
            Assert.That(rig.Animation(BodyRigTrigger.Walk, number)!.Gait, Is.EqualTo(gait), "It is that one.");
        }

        Assert.That(rig.WalkFor(0, BodyRigGait.Walk), Is.Null, "That pose has none.");
    }

    /// <summary>A walk whose foot is on the ground in two of three frames, going back by some pixels between them.</summary>
    [Test]
    [TestCase(4, 0, 12)]
    [TestCase(3, 7, 9)]
    [TestCase(-3, 0, null)]
    public void StridesKeepFeetStill(int back, int lift, int? stride)
    {
        var rig = new BodyRigData { Parts = { Block(BodyRigKind.Torso, -1, 10, 6, 12, 10), Block(BodyRigKind.Leg, 0, 14, 16, 4, 8) } };
        var walk = new BodyRigAnimation();
        // Forward is right in the east and left in the west.
        foreach (var (x, y) in new[] { (back, 0), (0, 0), (back / 2, -2 - lift) })
        {
            walk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = 1, X = new[] { 0, 0, x, -x }, Y = new[] { y, y, y, y } } } });
        }

        Assert.That(StudioBody.SuggestStride(rig, walk), Is.EqualTo(stride));
    }

    private static BodyRigPart Block(BodyRigKind kind, int parent, int left, int top, int width, int height)
    {
        var part = new BodyRigPart { Kind = kind, Parent = parent, Pixels = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)] };
        for (var i = 0; i < width * height * BodyRigRules.Facings; i++)
        {
            var at = i / BodyRigRules.Facings;
            part.Pixels.AsSpan(BodyRigRules.PixelIndex(BodyRigRules.FrameSize, i % BodyRigRules.Facings, left + at % width, top + at / width), 4).Fill(255);
        }

        return part;
    }
}
