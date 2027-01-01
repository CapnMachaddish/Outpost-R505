using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CharacterStudio;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using NUnit.Framework;
using Robust.Shared.Maths;
using Color = Robust.Shared.Maths.Color;

namespace Content.Tests._WG.BodyRig;

/// <summary>The frames of a body's animations: how they are stored, checked and put on the body, and kept right by edits.</summary>
[TestFixture]
[TestOf(typeof(BodyRigPose))]
public sealed class BodyRigAnimationTest
{
    private const int Torso = 0;
    private const int Leg = 1;
    private const int Foot = 2;

    /// <summary>A torso, a leg on it and a foot on that.</summary>
    private static BodyRigData Body()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Block(BodyRigKind.Torso, -1, 10, 6, 12, 10));
        rig.Parts.Add(Block(BodyRigKind.Leg, Torso, 12, 16, 4, 8));
        rig.Parts.Add(Block(BodyRigKind.Foot, Leg, 12, 24, 5, 3));
        return rig;
    }

    private static BodyRigPart Block(BodyRigKind kind, int parent, int left, int top, int width, int height)
    {
        return new BodyRigPart { Kind = kind, Side = kind == BodyRigKind.Torso ? BodyRigSide.Middle : BodyRigSide.Right, Parent = parent, Pixels = Sheet(left, top, width, height) };
    }

    private static byte[] Sheet(int left, int top, int width, int height)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = top; y < top + height; y++)
            {
                for (var x = left; x < left + width; x++)
                {
                    sheet.AsSpan(BodyRigRules.PixelIndex(BodyRigRules.FrameSize, f, x, y), 4).Fill(255);
                }
            }
        }

        return sheet;
    }

    /// <summary>Two frames: the leg up and aside with the foot drawn anew, and the torso down.</summary>
    private static BodyRigData Walker()
    {
        var rig = Body();
        var frames = new BodyRigAnimation();
        frames.Frames.Add(new BodyRigFrame { Time = 90 });
        frames.Frames.Add(new BodyRigFrame { Time = 150 });
        frames.Frames[0].Parts.Add(new BodyRigFramePart { Part = Leg, X = new[] { 1, -1, 2, -2 }, Y = new[] { -2, -2, -2, -2 } });
        frames.Frames[0].Parts.Add(new BodyRigFramePart { Part = Foot, Pixels = Sheet(13, 22, 5, 2) });
        frames.Frames[1].Parts.Add(new BodyRigFramePart { Part = Torso, Y = new[] { 1, 1, 1, 1 } });
        rig.Animations.Add(frames);
        return rig;
    }

    private static BodyRigFrame Frame(BodyRigData rig, int index)
    {
        return rig.Frames(BodyRigTrigger.Walk)![index];
    }

    private static string Check(BodyRigData rig, int maxFrames = BodyRigRules.MaxFramesCap)
    {
        return BodyRigRules.Validate(rig, BodyRigRules.Limits.Default with { MaxFrames = maxFrames });
    }

    /// <summary>A part kept from a large canvas moves no further than the one it is put on is wide.</summary>
    [Test]
    public void GraftedFramesStayInBounds()
    {
        var large = Body();
        StudioBody.Resize(large, BodyRigRules.MaxCanvas);
        var loop = new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = "Sway", Part = Foot };
        loop.Frames.Add(new BodyRigFrame
        {
            Parts = { new BodyRigFramePart { Part = Foot, X = new[] { 60, -60, 0, 1 }, Y = new[] { -60, 60, 0, 1 } } },
        });
        large.Animations.Add(loop);
        var body = Body();
        StudioBody.Graft(body, StudioBody.Extract(large, Foot), Leg);
        var moved = body.Animations[^1].Frames[0].Parts[0];
        Assert.That(moved.X, Is.EqualTo(new[] { 32, -32, 0, 1 }));
        Assert.That(moved.Y, Is.EqualTo(new[] { -32, 32, 0, 1 }));
        Assert.That(BodyRigRules.Validate(body, BodyRigRules.Limits.Widest), Is.Null);
    }

    /// <summary>Converting an old decoration keeps its pixels and can be undone in one step.</summary>
    [Test]
    public void DetachUnderwear()
    {
        var rig = Body();
        var index = rig.Parts.Count;
        var decoration = Block(BodyRigKind.None, Torso, 10, 12, 12, 3);
        rig.Parts.Add(decoration);
        var doc = new StudioDocument();
        doc.NewBody(rig, "Body");
        Assert.That(doc.CanDetachGarment(Torso), Is.False);
        // An item that a pose puts beside it would lose its place.
        doc.EditBody(body =>
        {
            var frame = new BodyRigFrame();
            var pack = frame.EnsureAnchor(BodyRigAnchorSlot.Back);
            (pack.Orders[0], pack.Beside[0]) = (BodyRigOrder.Over, index);
            body.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Bow", Frames = { frame } });
        });
        Assert.That(doc.CanDetachGarment(index), Is.False, "A pose goes by it.");
        Assert.That(doc.Undo(), Is.True, "That is undone.");
        Assert.That(doc.CanDetachGarment(index), Is.True, "Nothing does now.");
        Assert.That(doc.DetachGarment(index, CustomMarkingPlacement.Skin, 0), Is.Null);
        var key = doc.DetachGarment(index, CustomMarkingPlacement.UndergarmentBottom, 0);
        Assert.That(key, Is.Not.Null);
        Assert.That(doc.Body!.Parts, Has.Count.EqualTo(index));
        Assert.That(doc.Markings[0].Art!.Pixels, Is.EqualTo(decoration.Pixels));
        Assert.That(doc.Markings[0].Placement, Is.EqualTo(CustomMarkingPlacement.UndergarmentBottom));
        Assert.That(doc.Undo(), Is.True);
        Assert.That(doc.Markings, Is.Empty);
        Assert.That(doc.Body!.Parts[index].Pixels, Is.EqualTo(decoration.Pixels));
    }

    /// <summary>A species marking goes on a body that has no parts yet.</summary>
    [Test]
    public void MarkingsGoOnNothing()
    {
        var loose = new BodyRigData();
        loose.Parts.Add(Block(BodyRigKind.None, -1, 10, 6, 4, 4));
        var marking = new BodyRigMarking(loose, BodyRigKind.Torso, BodyRigSide.Middle, Sheet(10, 6, 12, 10));
        var body = new BodyRigData();
        Assert.That(StudioBody.AddMarking(body, marking, -1, out _), Is.Zero);
        Assert.That(body.Parts, Has.Count.EqualTo(1));
        Assert.That(body.Parts[0].Parent, Is.EqualTo(-1));
    }

    /// <summary>What is opened without a step is there before and after every other, and is kept through undo and redo.</summary>
    [Test]
    public void OpenedMarkingsOutliveSteps()
    {
        var doc = new StudioDocument();
        doc.NewBody(Body(), "Body");
        doc.EditBody(body => body.Parts[Leg].Name = "edited");
        doc.EditBody(body => body.Parts[Leg].Name = "again");
        doc.Undo();
        doc.AddMarking(new StudioMarking { Name = "opened" }, false);
        doc.Undo();
        Assert.That(doc.Markings, Has.Count.EqualTo(1));
        doc.Redo();
        doc.Redo();
        Assert.That(doc.Body!.Parts[Leg].Name, Is.EqualTo("again"));
        Assert.That(doc.Markings, Has.Count.EqualTo(1));
    }

    /// <summary>A marking whose library entry was deleted has to be saved, unless the character wears it as it is.</summary>
    [Test]
    public void DeletedMarkingsAreUnsaved()
    {
        var marking = new StudioMarking { Hash = "a", Name = "Own", Placement = CustomMarkingPlacement.Skin };
        Assert.That(marking.Unsaved, Is.True);
        var worn = marking with { Worn = new CustomMarking("a", CustomMarkingPlacement.Skin) };
        Assert.That(worn.Unsaved, Is.False);
        Assert.That((worn with { Placement = CustomMarkingPlacement.Skin + 1 }).Unsaved, Is.True);
    }

    [Test]
    public void StillBodiesKeepTheirBytes()
    {
        var still = BodyRigCodec.Encode(Body(), false);
        var walker = BodyRigCodec.Encode(Walker(), false);
        Assert.That(still[4], Is.EqualTo(4), "The hash of every body saved before depends on it.");
        Assert.That(walker[4], Is.EqualTo(5));
        walker[4] = still[4];
        Assert.That(walker.AsSpan(0, still.Length).ToArray(), Is.EqualTo(still), "Animations only come after all else.");
    }

    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public void StoresAnimations(bool png)
    {
        var rig = Walker();
        Assert.That(Check(rig), Is.Null);
        var read = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, png), BodyRigTestPixels.Read);
        Assert.That(read, Is.Not.Null);
        Assert.That(BodyRigCodec.Encode(read!, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)));
        Assert.Multiple(() =>
        {
            Assert.That(Frame(read!, 0).Time, Is.EqualTo(90));
            Assert.That(Frame(read!, 0).Get(Leg)!.X, Is.EqualTo(new[] { 1, -1, 2, -2 }));
            Assert.That(Frame(read!, 0).Get(Leg)!.Pixels, Is.Null);
            Assert.That(Frame(read!, 0).Get(Foot)!.Pixels, Is.EqualTo(Sheet(13, 22, 5, 2)));
        });

        // Cut short anywhere, it is refused and not thrown over.
        var bytes = BodyRigCodec.Encode(rig, png);
        for (var length = BodyRigCodec.Encode(Body(), png).Length; length < bytes.Length; length += 7)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null);
        }
    }

    /// <summary>The talk is stored and checked as the walk is: a body has one, and it goes after the walk.</summary>
    [Test]
    public void StoresTheTalk()
    {
        var rig = Walker();
        var talk = rig.Animations[0].Clone();
        talk.Trigger = BodyRigTrigger.Talk;
        talk.Frames[1].Time = 200;
        rig.Animations.Insert(0, talk);
        Assert.That(Check(rig), Is.Null);
        Assert.That(rig.Animations.ConvertAll(animation => animation.Trigger), Is.EqualTo(new[] { BodyRigTrigger.Walk, BodyRigTrigger.Talk }));

        var read = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigTestPixels.Read);
        Assert.That(read, Is.Not.Null);
        Assert.That(read!.Frames(BodyRigTrigger.Talk)![1].Time, Is.EqualTo(200));
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)));

        // Nothing new is stored for it, so a body that only talks is written as one that only walks.
        var talker = Walker();
        talker.Animations[0].Trigger = BodyRigTrigger.Talk;
        Assert.That(Check(talker), Is.Null);
        Assert.That(BodyRigCodec.Encode(talker, false)[4], Is.EqualTo(5));

        rig.Animations.Add(talk.Clone());
        Assert.That(Check(rig), Is.EqualTo("wg-body-rig-error-invalid"), "a body has one talk");
    }

    [Test]
    public void RejectsBadAnimations()
    {
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Parts[0].Part = 3);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Parts[0].X = new int[3]);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Parts[0].Y[2] = int.MinValue);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Parts[1].Pixels = new byte[4]);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Parts[1].Part = Leg);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Parts[0] = null!);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Time = BodyRigRules.MinFrameTime - 1);
        Refuses("wg-body-rig-error-invalid", rig => Frame(rig, 0).Time = BodyRigRules.MaxFrameTime + 1);
        Refuses("wg-body-rig-error-invalid", rig => rig.Animations.Add(rig.Animations[0].Clone()));
        Refuses("wg-body-rig-error-invalid", rig => rig.Animations[0].Trigger = (BodyRigTrigger) 200);
        Refuses("wg-body-rig-error-invalid", rig => rig.Animations[0] = null!);
        Refuses("wg-body-rig-error-invalid", rig => rig.Animations = null!);
        Refuses("wg-body-rig-error-frames", rig =>
        {
            while (rig.Animations[0].Frames.Count <= BodyRigRules.MaxFramesCap)
            {
                rig.Animations[0].Frames.Add(new BodyRigFrame());
            }
        });
        Refuses("wg-body-rig-error-redrawn", rig =>
        {
            for (var part = 3; part < BodyRigRules.MaxPartsCap; part++)
            {
                rig.Parts.Add(Block(BodyRigKind.None, Torso, 12, 10, 2, 2));
            }

            // Every part but the torso redrawn in every frame the walk has room for.
            while (rig.Animations[0].Frames.Count < BodyRigRules.MaxFramesCap)
            {
                var frame = new BodyRigFrame();
                for (var part = 1; part < BodyRigRules.MaxPartsCap; part++)
                {
                    frame.Parts.Add(new BodyRigFramePart { Part = part, Pixels = Sheet(10, 10, 4, 4) });
                }

                rig.Animations[0].Frames.Add(frame);
            }
        });

        // A frame in which the body can hardly be seen is as bad as such a body.
        Refuses("wg-body-rig-error-small-frame", rig => Frame(rig, 1).Parts[0].X[0] = BodyRigRules.FrameSize);
        Assert.That(Check(Walker(), 1), Is.EqualTo("wg-body-rig-error-frames"));
        Assert.That(Check(Walker(), 0), Is.EqualTo("wg-body-rig-error-frames-off"));
        Assert.That(Check(Body(), 0), Is.Null);

        // What changes nothing is dropped, and the rest put in order, so that equal bodies store equal bytes.
        var untidy = Walker();
        Frame(untidy, 0).Parts.Reverse();
        Frame(untidy, 1).Parts.Add(new BodyRigFramePart { Part = Leg });
        Assert.That(Check(untidy), Is.Null);
        Assert.That(BodyRigCodec.Encode(untidy, false), Is.EqualTo(BodyRigCodec.Encode(Walker(), false)));
        var empty = Body();
        empty.Animations.Add(new BodyRigAnimation());
        Assert.That(Check(empty), Is.Null);
        Assert.That(BodyRigCodec.Encode(empty, false), Is.EqualTo(BodyRigCodec.Encode(Body(), false)));
    }

    private static void Refuses(string error, Action<BodyRigData> spoil)
    {
        var rig = Walker();
        spoil(rig);
        Assert.That(Check(rig), Is.EqualTo(error));
    }

    /// <summary>The walker with two poses: one that is kept, and one that ends.</summary>
    private static BodyRigData Poser()
    {
        var rig = Walker();
        var kneel = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Kneel", Stays = true, Play = BodyRigPlay.Hold };
        kneel.Frames.Add(new BodyRigFrame { Time = 100 });
        kneel.Frames.Add(new BodyRigFrame { Time = 300 });
        kneel.Frames[1].Parts.Add(new BodyRigFramePart { Part = Torso, Y = new[] { 2, 2, 2, 2 } });
        rig.Animations.Add(kneel);
        var wave = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Wave", Play = BodyRigPlay.Once };
        wave.Frames.Add(new BodyRigFrame { Time = 200 });
        wave.Frames[0].Parts.Add(new BodyRigFramePart { Part = Foot, X = new[] { 1, 1, 1, 1 } });
        rig.Animations.Add(wave);
        return rig;
    }

    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public void StoresPoses(bool png)
    {
        var rig = Poser();
        Assert.That(Check(rig), Is.Null);
        var bytes = BodyRigCodec.Encode(rig, png);
        Assert.That(bytes[4], Is.EqualTo(6));
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)));
        Assert.Multiple(() =>
        {
            Assert.That(read.Count(BodyRigTrigger.Pose), Is.EqualTo(2));
            Assert.That(read.Animation(BodyRigTrigger.Pose)!.Name, Is.EqualTo("Kneel"));
            Assert.That(read.Animation(BodyRigTrigger.Pose)!.Play, Is.EqualTo(BodyRigPlay.Hold));
            Assert.That(read.Animation(BodyRigTrigger.Pose)!.Stays, Is.True);
            Assert.That(read.Animation(BodyRigTrigger.Pose, 1)!.Name, Is.EqualTo("Wave"));
            Assert.That(read.Animation(BodyRigTrigger.Pose, 1)!.Stays, Is.False);
            Assert.That(read.Animation(BodyRigTrigger.Pose, 2), Is.Null);
            Assert.That(read.Frames(BodyRigTrigger.Walk), Has.Count.EqualTo(2));
        });
        for (var length = BodyRigCodec.Encode(Body(), png).Length; length < bytes.Length; length += 7)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null);
        }
    }

    [Test]
    public void RejectsBadPoses()
    {
        Bad(BodyRigRules.PoseNameError, rig => rig.Animations[1].Name = "  ");
        Bad(BodyRigRules.PoseNameError, rig => rig.Animations[1].Name = "wave");
        Bad("wg-body-rig-error-invalid", rig => rig.Animations[1].Play = (BodyRigPlay) 9);
        Bad("wg-body-rig-error-poses", rig => Add(rig, BodyRigRules.MaxPosesCap - 1, 1));
        Bad("wg-body-rig-error-total-frames", rig =>
        {
            // Only a full walk, talk and every pose reach it.
            Add(rig, BodyRigRules.MaxPosesCap - rig.Count(BodyRigTrigger.Pose), BodyRigRules.MaxFramesCap);
            rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Talk });
            foreach (var animation in rig.Animations)
            {
                while (animation.Frames.Count < BodyRigRules.MaxFramesCap)
                {
                    animation.Frames.Add(new BodyRigFrame());
                }
            }
        });
        Assert.That(BodyRigRules.Validate(Poser(), BodyRigRules.Limits.Default with { MaxPoses = 1 }), Is.EqualTo("wg-body-rig-error-poses"));
        Assert.That(BodyRigRules.Validate(Poser(), BodyRigRules.Limits.Default with { MaxPoses = 0 }), Is.EqualTo("wg-body-rig-error-poses-off"));
        Assert.That(Check(Poser(), 0), Is.EqualTo("wg-body-rig-error-frames-off"));

        // The walk goes first and the poses keep their order, which is that of their actions.
        var mixed = Poser();
        mixed.Animations.Add(mixed.Animations[0]);
        mixed.Animations.RemoveAt(0);
        Assert.That(Check(mixed), Is.Null);
        Assert.That(BodyRigCodec.Encode(mixed, false), Is.EqualTo(BodyRigCodec.Encode(Poser(), false)));

        // Only poses have names and endings.
        var named = Walker();
        named.Animations[0].Name = "Trot";
        named.Animations[0].Stays = true;
        named.Animations[0].Play = BodyRigPlay.Once;
        Assert.That(Check(named), Is.Null);
        Assert.That(BodyRigCodec.Encode(named, false), Is.EqualTo(BodyRigCodec.Encode(Walker(), false)));

        static void Bad(string error, Action<BodyRigData> spoil)
        {
            var rig = Poser();
            spoil(rig);
            Assert.That(Check(rig), Is.EqualTo(error));
        }

        static void Add(BodyRigData rig, int poses, int frames)
        {
            for (var i = 0; i < poses; i++)
            {
                var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"More {i}" };
                for (var n = 0; n < frames; n++)
                {
                    pose.Frames.Add(new BodyRigFrame());
                }

                rig.Animations.Add(pose);
            }
        }
    }

    [Test]
    public void PosesEndAsTheirPlayerWants()
    {
        var pose = Poser().Animation(BodyRigTrigger.Pose)!;
        Assert.That(pose.Length, Is.EqualTo(400));
        foreach (var (play, after) in new[] { (BodyRigPlay.Loop, 0), (BodyRigPlay.Hold, 1), (BodyRigPlay.Once, -1) })
        {
            pose.Play = play;
            Assert.Multiple(() =>
            {
                Assert.That(pose.FrameAt(0), Is.Zero);
                Assert.That(pose.FrameAt(99), Is.Zero);
                Assert.That(pose.FrameAt(100), Is.EqualTo(1));
                Assert.That(pose.FrameAt(399), Is.EqualTo(1));
                Assert.That(pose.FrameAt(400), Is.EqualTo(after), $"{play}");
                Assert.That(pose.FrameAt(4_000_020), Is.EqualTo(after), $"{play}");
            });
        }
    }

    [Test]
    public void EditsKeepThePosesRight()
    {
        var rig = Poser();
        Assert.That(StudioBody.AddPose(rig, number => $"Pose {number}"), Is.EqualTo(2));
        Assert.That(rig.Animation(BodyRigTrigger.Pose, 2)!.Name, Is.EqualTo("Pose 3"));
        Assert.That(StudioBody.AddPose(rig, number => number == 4 ? "kneel" : $"Pose {number}"), Is.EqualTo(3));
        Assert.That(rig.Animation(BodyRigTrigger.Pose, 3)!.Name, Is.EqualTo("Pose 5"), "A name that is taken is passed over.");
        Assert.That(StudioBody.AddFrame(rig, BodyRigTrigger.Pose, 0, 2), Is.EqualTo(1));
        Assert.That(rig.Frames(BodyRigTrigger.Pose, 2), Has.Count.EqualTo(2));
        StudioBody.RemoveFrame(rig, BodyRigTrigger.Pose, 0, 3);
        Assert.That(rig.Count(BodyRigTrigger.Pose), Is.EqualTo(3));
        Assert.That(Check(rig), Is.Null);

        // A copy of a limb does in each pose what the limb does.
        var copy = StudioBody.Duplicate(rig, Foot, name => name);
        Assert.That(BodyRigPose.Moves(rig, rig.Frames(BodyRigTrigger.Pose, 1)![0])[copy][0], Is.EqualTo(Vector2i.Right));
        Assert.That(Check(rig), Is.Null);

        // One added from another body only where that has the same pose.
        var other = Poser();
        other.Animations[2].Name = "Salute";
        var first = StudioBody.Graft(other, StudioBody.Extract(Poser(), Foot), Leg);
        Assert.That(BodyRigPose.Moves(other, other.Frames(BodyRigTrigger.Pose, 1)![0])[first][0], Is.EqualTo(Vector2i.Zero));
        Assert.That(Check(other), Is.Null);
    }

    /// <summary>The poser with a second kept pose after the one that ends, and a walk of two frames for each kept one.</summary>
    private static BodyRigData PoseWalker()
    {
        var rig = Poser();
        rig.Animations[1].Frames[1].Parts.Add(new BodyRigFramePart { Part = Foot, Pixels = Sheet(12, 23, 6, 2) });
        rig.Animations.Add(new BodyRigAnimation
        {
            Trigger = BodyRigTrigger.Pose,
            Name = "Crouch",
            Stays = true,
            Frames = { new BodyRigFrame { Parts = { new BodyRigFramePart { Part = Torso, Y = new[] { 3, 3, 3, 3 } } } } },
        });
        // Made out of order, to be put in it.
        foreach (var pose in new[] { 2, 0 })
        {
            var walk = BodyRigData.WalkOf(pose);
            StudioBody.AddFrame(rig, BodyRigTrigger.Walk, -1, walk);
            StudioBody.AddFrame(rig, BodyRigTrigger.Walk, 0, walk);
            rig.Frames(BodyRigTrigger.Walk, walk)![1].Ensure(Leg).X = new[] { 1, 1, 1, 1 };
        }

        return rig;
    }

    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public void StoresWalksOfPoses(bool png)
    {
        var rig = PoseWalker();
        Assert.That(Check(rig), Is.Null, "A kept pose may have a walk.");
        Assert.That(rig.Animations.ConvertAll(animation => (animation.Trigger, animation.Pose)), Is.EqualTo(new[]
        {
            (BodyRigTrigger.Walk, -1), (BodyRigTrigger.Walk, 0), (BodyRigTrigger.Walk, 2),
            (BodyRigTrigger.Pose, -1), (BodyRigTrigger.Pose, -1), (BodyRigTrigger.Pose, -1),
        }), "The standing walk goes first, and the others in the order of their poses.");

        var bytes = BodyRigCodec.Encode(rig, png);
        Assert.That(bytes[4], Is.EqualTo(13), "The version that holds them.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read, Is.Not.Null, "It is read again.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Nothing is lost.");
        Assert.Multiple(() =>
        {
            Assert.That(read.Animation(BodyRigTrigger.Walk)!.Pose, Is.EqualTo(-1), "Number 0 is the standing walk.");
            Assert.That(read.Animation(BodyRigTrigger.Walk, 1)!.Pose, Is.Zero, "The first pose's walk.");
            Assert.That(read.Animation(BodyRigTrigger.Walk, 2), Is.Null, "The pose that ends has none.");
            Assert.That(read.Animation(BodyRigTrigger.Walk, 3)!.Pose, Is.EqualTo(2), "The third pose's walk.");
            Assert.That(read.Clone().Animation(BodyRigTrigger.Walk, 3)?.Frames, Has.Count.EqualTo(2), "A copy keeps it.");
        });
        for (var length = BodyRigCodec.Encode(Body(), png).Length; length < bytes.Length; length += 7)
        {
            Assert.That(BodyRigCodec.Decode(bytes.AsSpan(0, length).ToArray(), BodyRigTestPixels.Read), Is.Null, $"Cut at {length}.");
        }

        // The version implies the fields of all before it.
        rig.Parts.Add(Block(BodyRigKind.None, Torso, 12, 8, 4, 2));
        rig.Parts[^1].Visor = true;
        rig.Parts[^1].Tint = BodyRigTint.Custom;
        rig.Parts[^1].Colour = 0x123456;
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Scale = 150, Turn = new[] { 90, 0, 0, 0 } });
        read = BodyRigCodec.Decode(BodyRigCodec.Encode(rig, png), BodyRigTestPixels.Read)!;
        Assert.That(read, Is.Not.Null, "With what other versions added, it is read too.");
        Assert.That(read.Parts[^1].Visor, Is.True, "The visor is kept.");
        Assert.That(read.Parts[^1].Colour, Is.EqualTo(0x123456), "The colour is kept.");
        Assert.That(read.Anchors[0].Scale, Is.EqualTo(150), "The size is kept.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Nothing of it is lost.");
    }

    /// <summary>A body without a pose's walk is stored as before, whatever pose is noted on what isn't a walk.</summary>
    [Test]
    public void OnlyWalksOfPosesNeedTheirVersion()
    {
        Assert.That(BodyRigCodec.Encode(Poser(), false)[4], Is.EqualTo(6), "Poses and a standing walk need no more than before.");
        var walks = PoseWalker();
        StudioBody.RemoveWalk(walks, 0);
        StudioBody.RemoveWalk(walks, 2);
        var bytes = BodyRigCodec.Encode(walks, false);
        Assert.That(bytes[4], Is.EqualTo(6), "Without them it goes back to the version it had.");
        Assert.That(BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!.Animations.TrueForAll(animation => animation.Pose == -1), Is.True,
            "An older version has no walks of poses.");

        var stray = Poser();
        stray.Animations[1].Pose = 1;
        Assert.That(BodyRigCodec.Encode(stray, false), Is.EqualTo(BodyRigCodec.Encode(Poser(), false)), "Only a walk is of a pose.");
        Assert.That(Check(stray), Is.Null, "It is put right.");
        Assert.That(stray.Animations[1].Pose, Is.EqualTo(-1), "It is put right.");
    }

    [Test]
    public void RejectsBadWalksOfPoses()
    {
        Bad("wg-body-rig-error-pose-walk", rig => rig.Animation(BodyRigTrigger.Walk, 3)!.Pose = 3, "There is no such pose.");
        Bad("wg-body-rig-error-pose-walk", rig => rig.Animation(BodyRigTrigger.Walk, 3)!.Pose = -2, "Nor such a number.");
        Bad("wg-body-rig-error-pose-walk", rig => rig.Animation(BodyRigTrigger.Walk, 3)!.Pose = 1, "That pose isn't kept.");
        Bad("wg-body-rig-error-pose-walk", rig => rig.Animation(BodyRigTrigger.Pose)!.Stays = false, "The pose is kept no more.");
        Bad("wg-body-rig-error-invalid", rig => rig.Animation(BodyRigTrigger.Walk, 3)!.Pose = 0, "A pose has one walk.");
        Bad("wg-body-rig-error-invalid", rig => rig.Animation(BodyRigTrigger.Walk, 3)!.Pose = -1, "The standing body has one walk.");
        Bad("wg-body-rig-error-frames", rig =>
        {
            while (rig.Frames(BodyRigTrigger.Walk, 1)!.Count <= BodyRigRules.MaxFramesCap)
            {
                StudioBody.AddFrame(rig, BodyRigTrigger.Walk, 0, 1);
            }
        }, "It has as many frames as any animation.");
        Assert.That(Check(PoseWalker(), 0), Is.EqualTo("wg-body-rig-error-frames-off"), "Animations are off.");

        // Bytes that name a pose that isn't there are refused as they are read.
        var missing = PoseWalker();
        missing.Animation(BodyRigTrigger.Walk, 3)!.Pose = 3;
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(missing, false), BodyRigTestPixels.Read), Is.Null, "There are three poses.");

        // A body may have no walk but a pose's.
        var only = PoseWalker();
        only.Animations.RemoveAt(0);
        Assert.That(Check(only), Is.Null, "A standing walk isn't needed.");
        Assert.That(only.Frames(BodyRigTrigger.Walk), Is.Null, "A pose's walk isn't the standing one.");

        // A pose without frames is dropped with its walk, and the others stay with theirs.
        var empty = PoseWalker();
        empty.Animation(BodyRigTrigger.Pose)!.Frames.Clear();
        Assert.That(Check(empty), Is.Null, "What is empty is dropped.");
        Assert.That(empty.Animation(BodyRigTrigger.Walk, 1), Is.Null, "Its walk goes with it.");
        Assert.That(empty.Animation(BodyRigTrigger.Walk, 2), Is.Not.Null, "The other's is renumbered.");

        static void Bad(string error, Action<BodyRigData> spoil, string why)
        {
            var rig = PoseWalker();
            spoil(rig);
            Assert.That(Check(rig), Is.EqualTo(error), why);
        }
    }

    [Test]
    public void EditsKeepTheWalksOfPosesRight()
    {
        // The first frame is the pose's last, art and all, and is changed by itself.
        var rig = PoseWalker();
        var last = rig.Frames(BodyRigTrigger.Pose)![1];
        var first = rig.Frames(BodyRigTrigger.Walk, 1)![0];
        Assert.That(first.Get(Torso)!.Y, Is.EqualTo(last.Get(Torso)!.Y), "It moves as the pose does.");
        Assert.That(first.Get(Foot)!.Pixels, Is.EqualTo(Sheet(12, 23, 6, 2)), "What is drawn anew comes along.");
        Assert.That(first.Time, Is.EqualTo(BodyRigFrame.DefaultTime), "It shows as long as a step does.");
        first.Get(Torso)!.Y[0] = 9;
        Assert.That(last.Get(Torso)!.Y[0], Is.EqualTo(2), "The pose stays as it is.");
        Assert.That(StudioBody.AddFrame(rig, BodyRigTrigger.Walk, -1, 1), Is.EqualTo(2), "One more goes at the end.");
        Assert.That(rig.Frames(BodyRigTrigger.Walk, 1)![2].Get(Torso)!.Y[0], Is.EqualTo(2), "It starts from the pose too.");
        Assert.That(rig.Frames(BodyRigTrigger.Walk), Has.Count.EqualTo(2), "The standing walk has the frames it had.");

        // Taken out, a pose takes its walk along, and the later one keeps its own.
        StudioBody.RemoveFrame(rig, BodyRigTrigger.Pose, 0);
        Assert.That(rig.Animation(BodyRigTrigger.Walk, 1), Is.Not.Null, "The pose has a frame left.");
        StudioBody.RemoveFrame(rig, BodyRigTrigger.Pose, 0);
        Assert.That(rig.Animation(BodyRigTrigger.Pose, 1)!.Name, Is.EqualTo("Crouch"), "The poses move up.");
        Assert.That(rig.Animation(BodyRigTrigger.Walk, 1), Is.Null, "Its walk is gone.");
        Assert.That(rig.Frames(BodyRigTrigger.Walk, 2)![0].Get(Torso)!.Y[0], Is.EqualTo(3), "Crouch has its walk still.");
        Assert.That(rig.Frames(BodyRigTrigger.Walk), Has.Count.EqualTo(2), "The standing walk stays.");
        Assert.That(Check(rig), Is.Null, "It is a good body.");
        var wave = rig.Animation(BodyRigTrigger.Pose);
        rig.RemoveAnimations(animation => animation == wave);
        Assert.That(rig.Frames(BodyRigTrigger.Walk, 1)![0].Get(Torso)!.Y[0], Is.EqualTo(3), "Nor does it lose it to one without.");
        StudioBody.RemoveFrame(rig, BodyRigTrigger.Walk, 0, 1);
        StudioBody.RemoveFrame(rig, BodyRigTrigger.Walk, 0, 1);
        Assert.That(rig.Animations, Has.Count.EqualTo(2), "The walk goes with its last frame, and nothing else.");

        // Parts bring what they do in it along where both bodies have the same pose there.
        foreach (var (name, moves) in new[] { ("Kneel", 1), ("Bow", 0) })
        {
            var other = PoseWalker();
            other.Animation(BodyRigTrigger.Pose)!.Name = name;
            var leg = StudioBody.Graft(other, StudioBody.Extract(PoseWalker(), Leg), Torso);
            Assert.That(BodyRigPose.Moves(other, other.Frames(BodyRigTrigger.Walk, 1)![1])[leg][0].X, Is.EqualTo(moves), $"Into {name}.");
            Assert.That(BodyRigPose.Moves(other, other.Frames(BodyRigTrigger.Walk, 3)![1])[leg][0].X, Is.EqualTo(1), "Into the same pose.");
            Assert.That(Check(other), Is.Null, "It is a good body.");
        }

        // Reordered parts keep what they do.
        var moved = PoseWalker();
        var at = StudioBody.Reorder(moved, Leg, 3);
        Assert.That(moved.Frames(BodyRigTrigger.Walk, 1)![1].Get(at)!.X, Is.All.EqualTo(1), "The leg moves still.");
    }

    /// <summary>
    /// Written by the build of 2026-12-30 (c6661d4242e), whose bodies are saved: a walk, a pose with a walk of its own, one that ends, a
    /// loop that waits and a bag in a box.
    /// </summary>
    private const string Saved =
        "V0dCUg0BIAAAAwABAAAAAAAAAAAAAAABAAEAAQABAAEAAOUAAACJUE5HDQoaCgAAAA1JSERSAAAAQAAAAEAIBgAAAKppcd4AAAAJcEhZcwAADsQAAA7EAZUrDhsAAACXSURBVHic7doxDYAwFADRI0"
        + "EMEtCCQLQgATdgoSSwcPfmnza5/KFDZ+QKgFwBkCvA6OCxLdeTg9f9nHjRV/e3AcgVALkCIFcA5AowOvj2y+6pr+5vA5ArAHIFQK4AyBUAuQIgVwDkCoBcAZArAHIFGB3sf8BPFQC5AiBXAOQKgFz/"
        + "A5ArAHIFQK4AyBUAuQIgVwDkCoDcDUcbF93Qi+LAAAAAAElFTkSuQmCCAAUCAQAAAAAAAAAAAAEAAQABAAEAAQAA5gAAAIlQTkcNChoKAAAADUlIRFIAAABAAAAAQAgGAAAAqmlx3gAAAAlwSFlzAA"
        + "AOxAAADsQBlSsOGwAAAJhJREFUeJzt2rENgzAUANFDYhhGYBYGzCwZgW2gpbUUXOTudS6+LJ2+5MYrcgVArgDIFQC5AiBXAOQKgFwBkCvA6MD32K7nef+cCxP9+v42ALkCIFcA5AowOjD73X/7/jYA"
        + "uQIgVwDkCoBcAZArAHIFQK4AyBUAuQIgVwDkCjA60P+AP1MA5AqAXAGQ638AcgVArgDIFQC5G6gzF93/ww71AAAAAElFTkSuQmCCAAcCAQAAAAAAAAAAAAIAAgACAAIAAQAA5gAAAIlQTkcNChoKAA"
        + "AADUlIRFIAAABAAAAAQAgGAAAAqmlx3gAAAAlwSFlzAAAOxAAADsQBlSsOGwAAAJhJREFUeJzt2rEJhEAUANERLMYSrMUCr5YrwW40NxKOXThmXrjBXxh++FfkCoBcAZArAHIFGDX4e2zX823/nAuT"
        + "vP2/DUBuWICZ6/7L/20AcgVArgDIFQC5AiBXAOQKgFwBkCsAcgVArgDIFQC5AiBXAOS6D0CuAKMGdx/wJwqAXAGQKwByBUCuAMgVALkCIFcA5AqAnD7ADQwoF90GlHWMAAAAAElFTkSuQmCCAQYAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAABkAAAAAAAAAAACCAQKDAAABQAAAAAAAAACWgABAQABAAEAAQABAAAAlgABAQD/AP8A/wD/AAAAAAAAAAAAAQJ4AAEBAAEBAQEBAQEBAAB4AAEBAP8B/wH/Af8B"
        + "AAABB1JlYXIgVXABAQAAAAJkAAEAAAABAAEAAQABAAAsAQIAAAACAAIAAgACBB4AAAABAQAAAAAAAAAAAOcAAACJUE5HDQoaCgAAAA1JSERSAAAAQAAAAEAIBgAAAKppcd4AAAAJcEhZcwAADsQAAA"
        + "7EAZUrDhsAAACZSURBVHic7dqxDYMwFADRQ2IYRmAWBswsGYFtoKW1FFzk7nUuviydvuTGK3IFQK4AyBUAuQIgVwDkCoBcAZArAHLDAb7Hdj3P++dcmOjX97cByBUAuQIgV4DRgdnv/tv3twHIFQC5"
        + "AiBXAOQKgFwBkCsAcgVArgDIFQC5AiBXgNGB/gf8mQIgVwDkCoBc/wOQKwByBUBOH+AGs/4X3Xj9/lEAAAAASUVORK5CYIIAAQRXYXZlAgAAAAAByAABAQACAAIAAgACAAAAAgNXYWcAAAMAAQAH0A"
        + "AjKAJkAAECAAD/AP8A/wD/AABkAAECAAABAAEAAQABAAA=";

    /// <summary>What that build saved is read as it was: poses are struck from the standing body, and walks go by time.</summary>
    [Test]
    public void SavedBodiesAreReadAsBefore()
    {
        var bytes = Convert.FromBase64String(Saved);
        var rig = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read);
        Assert.That(rig, Is.Not.Null, "It is read.");
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var raw = BodyRigCodec.Encode(rig!, false);
        Assert.That(raw[4], Is.EqualTo(13), "It needs no more than it did.");
        Assert.That(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(raw)).ToLowerInvariant(),
            Is.EqualTo("b7b399fc7c576238d3d120e4bd76531e6ed6565a784198d43df5d10b7ecdd517"), "Its hash is what it was.");
        Assert.That(rig.Animations.ConvertAll(animation => (animation.Trigger, animation.Pose, animation.From, animation.Stride, animation.Gait)), Is.EqualTo(new[]
        {
            (BodyRigTrigger.Walk, -1, -1, 0, BodyRigGait.Walk), (BodyRigTrigger.Walk, 0, -1, 0, BodyRigGait.Walk), (BodyRigTrigger.Pose, -1, -1, 0, BodyRigGait.Walk),
            (BodyRigTrigger.Pose, -1, -1, 0, BodyRigGait.Walk), (BodyRigTrigger.Loop, -1, -1, 0, BodyRigGait.Walk),
        }), "Nothing of it is new.");
        Assert.That((rig.Animations[4].ShortestWait, rig.Animations[4].LongestWait, rig.Anchors[0].Boxes[2].IsSet), Is.EqualTo((2000, 9000, true)), "All of it is there.");
    }

    /// <summary>Where poses start, strides and runs are stored in a version of their own, and only for bodies with any.</summary>
    [Test]
    [TestCase(BodyRigForm.Raw)]
    [TestCase(BodyRigForm.Png)]
    [TestCase(BodyRigForm.Packed)]
    public void StoresTheFlow(BodyRigForm form)
    {
        foreach (var change in new Action<BodyRigData>[]
                 {
                     rig => rig.Animation(BodyRigTrigger.Pose, 2)!.From = 0,
                     rig => rig.Animation(BodyRigTrigger.Walk)!.Stride = BodyRigRules.MaxStride,
                     rig => rig.Animation(BodyRigTrigger.Walk, 1)!.Gait = BodyRigGait.Run,
                 })
        {
            var rig = PoseWalker();
            change(rig);
            Assert.That(Check(rig), Is.Null, "It is a good body.");
            var bytes = BodyRigCodec.Encode(rig, form);
            Assert.That(bytes[4], Is.EqualTo(14), "It needs the version that holds it.");
            var read = form == BodyRigForm.Packed ? BodyRigCodec.Unpack(bytes, BodyRigCaps.Ordinary, out _) : BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read);
            Assert.That(read, Is.Not.Null, "It is read.");
            Assert.That(read!.Animations.ConvertAll(animation => (animation.From, animation.Stride, animation.Gait)),
                Is.EqualTo(rig.Animations.ConvertAll(animation => (animation.From, animation.Stride, animation.Gait))), "Nothing is lost.");
            Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Its hash stays.");
            Assert.That(BodyRigCodec.Encode(rig.Clone(), false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "A copy is the same.");
        }

        Assert.That(BodyRigCodec.Encode(PoseWalker(), form)[4], Is.EqualTo(13), "Without any it is as before.");
    }

    [Test]
    public void RejectsBadFlow()
    {
        const string from = "wg-body-rig-error-pose-from";
        Bad(from, rig => rig.Animation(BodyRigTrigger.Pose)!.From = 0, "From itself.");
        Bad(from, rig => (rig.Animation(BodyRigTrigger.Pose)!.From, rig.Animation(BodyRigTrigger.Pose, 2)!.From) = (2, 0), "In a circle.");
        Bad(from, rig => rig.Animation(BodyRigTrigger.Pose, 2)!.From = 3, "From one that isn't there.");
        Bad(from, rig => rig.Animation(BodyRigTrigger.Pose, 2)!.From = -2, "Nor such a number.");
        Bad(from, rig => rig.Animation(BodyRigTrigger.Pose, 2)!.From = 1, "From one that ends.");
        Bad("wg-body-rig-error-invalid", rig => rig.Animation(BodyRigTrigger.Walk)!.Stride = BodyRigRules.MaxStride + 1, "Too far.");
        Bad("wg-body-rig-error-invalid", rig => rig.Animation(BodyRigTrigger.Walk)!.Stride = -1, "Backwards.");
        Bad("wg-body-rig-error-invalid", rig => rig.Animation(BodyRigTrigger.Walk)!.Gait = (BodyRigGait) 2, "No such gait.");
        Bad(null, rig => rig.Animations.Add(new BodyRigAnimation { Pose = 2, Gait = BodyRigGait.Run, Frames = { new BodyRigFrame() } }), "A pose may have both.");
        Bad("wg-body-rig-error-invalid", rig =>
        {
            rig.Animations.Add(new BodyRigAnimation { Pose = 2, Gait = BodyRigGait.Run, Frames = { new BodyRigFrame() } });
            rig.Animations.Add(new BodyRigAnimation { Pose = 2, Gait = BodyRigGait.Run, Frames = { new BodyRigFrame() } });
        }, "But one of each.");

        // A stranger's bytes are refused as they are read.
        var missing = PoseWalker();
        missing.Animation(BodyRigTrigger.Pose, 2)!.From = 3;
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(missing, false), BodyRigTestPixels.Read), Is.Null, "There are three poses.");

        // What says nothing on another animation is dropped.
        var stray = PoseWalker();
        (stray.Animation(BodyRigTrigger.Pose)!.Stride, stray.Animation(BodyRigTrigger.Walk)!.From) = (9, 1);
        Assert.That(Check(stray), Is.Null, "It is put right.");
        Assert.That(BodyRigCodec.Encode(stray, false), Is.EqualTo(BodyRigCodec.Encode(Checked(), false)), "Nothing of it is left.");

        static BodyRigData Checked()
        {
            var rig = PoseWalker();
            Check(rig);
            return rig;
        }

        static void Bad(string error, Action<BodyRigData> spoil, string why)
        {
            var rig = PoseWalker();
            spoil(rig);
            Assert.That(Check(rig), Is.EqualTo(error), why);
        }
    }

    /// <summary>What was struck from a pose that goes, or that ends now, is struck from where that was.</summary>
    [Test]
    public void EditsKeepTheTreeOfPoses()
    {
        static BodyRigData Tree()
        {
            var rig = Body();
            foreach (var (name, from) in new[] { ("Lie", -1), ("Roll", 0), ("Stretch", 1), ("Sit", -1) })
            {
                rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = name, From = from, Play = BodyRigPlay.Hold, Frames = { new BodyRigFrame(), new BodyRigFrame() } });
            }

            Assert.That(Check(rig), Is.Null, "It is a good body.");
            return rig;
        }

        static List<(string, int)> Of(BodyRigData rig) => rig.Animations.ConvertAll(pose => (pose.Name, pose.From));

        var gone = Tree();
        gone.RemoveAnimations(pose => pose.Name == "Roll");
        Assert.That(Of(gone), Is.EqualTo(new[] { ("Lie", -1), ("Stretch", 0), ("Sit", -1) }), "One goes from the middle.");
        gone = Tree();
        gone.RemoveAnimations(pose => pose.Name is "Lie" or "Roll");
        Assert.That(Of(gone), Is.EqualTo(new[] { ("Stretch", -1), ("Sit", -1) }), "Two do.");
        Assert.That(Check(gone), Is.Null, "It is a good body.");

        var ends = Tree();
        StudioBody.SetPlay(ends, 1, BodyRigPlay.Once);
        Assert.That(Of(ends), Is.EqualTo(new[] { ("Lie", -1), ("Roll", 0), ("Stretch", 0), ("Sit", -1) }), "Nothing starts from one that ends.");
        Assert.That(Check(ends), Is.Null, "It is a good body still.");

        var tree = Tree();
        Assert.That(new[] { -1, 0, 1, 2, 3 }.Where(from => StudioBody.CanStartFrom(tree, 0, from)), Is.EqualTo(new[] { -1, 3 }), "Not from what starts from it.");
        Assert.That(new[] { -1, 0, 1, 2, 3 }.Where(from => StudioBody.CanStartFrom(ends, 3, from)), Is.EqualTo(new[] { -1, 0, 2 }), "Nor from what ends.");
    }

    /// <summary>What a part holds goes with it when it is moved, though another holds on its side before it.</summary>
    [Test]
    public void HeldItemsGoWithEveryHand()
    {
        var rig = Body();
        rig.Parts.Add(Block(BodyRigKind.Hand, Torso, 20, 12, 3, 3));
        rig.Parts.Add(Block(BodyRigKind.Hand, Torso, 20, 16, 3, 3));
        var by = new Vector2i[BodyRigRules.Facings];
        Array.Fill(by, new Vector2i(2, 1));
        StudioBody.Move(rig, new List<int> { Foot, 4 }, by);
        Assert.Multiple(() =>
        {
            Assert.That(rig.GetAnchor(BodyRigAnchorSlot.Hand, 4)?.X, Is.EqualTo(new[] { 2, 2, 2, 2 }));
            Assert.That(rig.GetAnchor(BodyRigAnchorSlot.Hand, 4)?.Y, Is.EqualTo(new[] { 1, 1, 1, 1 }));
            Assert.That(rig.GetAnchor(BodyRigAnchorSlot.Hand, 3), Is.Null, "A hand that wasn't moved holds as it did.");
            Assert.That(rig.GetAnchor(BodyRigAnchorSlot.Hand, Foot), Is.Null, "A foot holds nothing.");
            Assert.That(Check(rig), Is.Null);
        });
    }

    [Test]
    public void FramesMovePartsWithTheirParents()
    {
        var rig = Walker();
        var before = BodyRigCodec.Encode(rig, false);
        var moves = BodyRigPose.Moves(rig, Frame(rig, 0));
        var posed = BodyRigPose.Apply(rig, Frame(rig, 0));
        Assert.Multiple(() =>
        {
            Assert.That(moves[Torso][0], Is.EqualTo(Vector2i.Zero));
            Assert.That(moves[Leg][2], Is.EqualTo(new Vector2i(2, -2)));
            Assert.That(moves[Foot][2], Is.EqualTo(new Vector2i(2, -2)), "The foot goes with the leg.");
            Assert.That(posed.Parts[Torso].Pixels, Is.SameAs(rig.Parts[Torso].Pixels));
            Assert.That(posed.Parts[Leg].Pixels, Is.Not.EqualTo(rig.Parts[Leg].Pixels));
            Assert.That(BodyRigRules.Opaque(posed.Parts[Leg], 32, 2, 14, 14), Is.True);
            Assert.That(BodyRigRules.Opaque(posed.Parts[Leg], 32, 2, 12, 14), Is.False);
            Assert.That(posed.Parts[Foot].Pixels, Is.EqualTo(Sheet(13, 22, 5, 2)), "What is drawn anew isn't moved further.");
            Assert.That(posed.Animations, Is.Empty);
        });

        foreach (var move in BodyRigPose.Moves(rig, Frame(rig, 1)))
        {
            Assert.That(move, Is.All.EqualTo(new Vector2i(0, 1)));
        }

        Assert.That(BodyRigCodec.Encode(rig, false), Is.EqualTo(before), "Posing changes nothing of the body.");
        var tinted = Walker();
        tinted.Parts[Foot].Tint = BodyRigTint.Skin;
        var red = BodyRigRules.Tint(tinted, Color.Red, Color.White);
        var at = BodyRigRules.PixelIndex(32, 0, 14, 22);
        Assert.That(Frame(red, 0).Get(Foot)!.Pixels![at + 1], Is.Zero);
        Assert.That(Frame(tinted, 0).Get(Foot)!.Pixels![at + 1], Is.EqualTo(255));
    }

    [Test]
    public void WhatLeavesTheCanvasIsLost()
    {
        var sheet = Sheet(0, 0, 32, 32);
        var by = new[] { new Vector2i(3, -4), new Vector2i(-40, 0), new Vector2i(0, 33), Vector2i.Zero };
        var shifted = BodyRigPose.Shift(sheet, 32, by);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < 32; y++)
            {
                for (var x = 0; x < 32; x++)
                {
                    var from = new Vector2i(x, y) - by[f];
                    var expected = from.X is >= 0 and < 32 && from.Y is >= 0 and < 32 ? 255 : 0;
                    Assert.That(shifted[BodyRigRules.PixelIndex(32, f, x, y) + 3], Is.EqualTo(expected), $"{f} {x} {y}");
                }
            }
        }
    }

    [Test]
    public void AnchorsHaveCarriers()
    {
        var rig = Body();
        Assert.That(BodyRigPose.Carrier(rig, BodyRigAnchorSlot.Head, -1), Is.EqualTo(Torso), "Without a head.");
        rig.Parts.Add(Block(BodyRigKind.Head, Torso, 12, 0, 8, 6));
        Assert.Multiple(() =>
        {
            Assert.That(BodyRigPose.Carrier(rig, BodyRigAnchorSlot.Mask, -1), Is.EqualTo(3));
            Assert.That(BodyRigPose.Carrier(rig, BodyRigAnchorSlot.Back, -1), Is.EqualTo(Torso));
            Assert.That(BodyRigPose.Carrier(rig, BodyRigAnchorSlot.Hand, Foot), Is.EqualTo(Foot));
        });
    }

    /// <summary>What can be a weapon is seen from some side and stays on the canvas, between all that places it.</summary>
    [Test]
    public void WeaponsAreSeen()
    {
        var rig = Body();
        var standing = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Hides = new[] { true, true, true, false }, X = new[] { 0, 0, 0, 12 } };
        var frame = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Hides = new[] { false, false, false, true }, X = new[] { 0, 0, 0, 12 } };

        BodyRigPlace Of(BodyRigAnchorSlot slot, int facing, params BodyRigAnchor[] anchors)
        {
            return BodyRigPlace.Of(rig, slot, facing, new List<BodyRigAnchor>(anchors));
        }

        Assert.Multiple(() =>
        {
            Assert.That(Of(BodyRigAnchorSlot.Back, 0, standing, null).Hidden, Is.True);
            Assert.That(Of(BodyRigAnchorSlot.Back, 3, standing, null).Hidden, Is.False);
            Assert.That(Of(BodyRigAnchorSlot.Back, 0, standing, frame).Hidden, Is.False, "Hidden from every side between them.");
            Assert.That(Of(BodyRigAnchorSlot.Back, 3, standing, frame).Hidden, Is.False);
            Assert.That(Of(BodyRigAnchorSlot.Hair, 0, standing, frame).Hidden, Is.True);
            Assert.That(Of(BodyRigAnchorSlot.Back, 3, standing, null).Move.X, Is.EqualTo(12));
            Assert.That(Of(BodyRigAnchorSlot.Back, 3, standing, frame).Move.X, Is.EqualTo(16));
            Assert.That(Of(BodyRigAnchorSlot.Hair, 3, standing, frame).Move.X, Is.EqualTo(24));
        });

        rig.Canvas = BodyRigRules.MaxCanvas;
        rig.FrameX = 4;
        Assert.That(BodyRigRules.Reach(rig, new Vector2i(-99, 99)), Is.EqualTo(new Vector2i(-20, 48 - rig.FrameY)));
        Assert.That(BodyRigRules.Reach(rig, new Vector2i(99, 0)).X, Is.EqualTo(44));
    }

    [Test]
    public void PartsAreMovedInAFrame()
    {
        var rig = Walker();
        var up = new[] { new Vector2i(0, -1), new Vector2i(0, -1), new Vector2i(0, -1), new Vector2i(0, -1) };

        // With what is attached: only the leg's own move changes, and the foot drawn anew goes along.
        StudioBody.Pose(rig, Frame(rig, 0), Leg, up, true);
        Assert.That(Frame(rig, 0).Get(Leg)!.Y, Is.All.EqualTo(-3));
        Assert.That(Frame(rig, 0).Get(Foot)!.Y, Is.All.Zero);
        Assert.That(Frame(rig, 0).Get(Foot)!.Pixels, Is.EqualTo(Sheet(13, 21, 5, 2)));

        // Without: the foot is told to stay where it was.
        StudioBody.Pose(rig, Frame(rig, 1), Leg, up, false);
        var moves = BodyRigPose.Moves(rig, Frame(rig, 1));
        Assert.That(moves[Leg][0], Is.EqualTo(Vector2i.Zero));
        Assert.That(moves[Foot][0], Is.EqualTo(new Vector2i(0, 1)));

        StudioBody.ResetPart(rig, Frame(rig, 0), Foot);
        Assert.That(Frame(rig, 0).Get(Foot), Is.Null);
        StudioBody.ResetPart(rig, Frame(rig, 0), Leg);
        Assert.That(Frame(rig, 0).Parts, Is.Empty);
    }

    [Test]
    public void EditsKeepTheFramesRight()
    {
        // Taken out, the leg leaves its move to the foot.
        var rig = Walker();
        StudioBody.Remove(rig, Leg);
        Assert.That(rig.Parts[1].Kind, Is.EqualTo(BodyRigKind.Foot));
        Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[1][2], Is.EqualTo(new Vector2i(2, -2)));
        Assert.That(Frame(rig, 0).Get(1)!.Pixels, Is.EqualTo(Sheet(13, 22, 5, 2)));
        Assert.That(Check(rig), Is.Null);

        rig = Walker();
        var at = StudioBody.Reorder(rig, Leg, 3);
        Assert.That(at, Is.EqualTo(2));
        Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[at][2], Is.EqualTo(new Vector2i(2, -2)));
        Assert.That(Frame(rig, 0).Get(1)!.Pixels, Is.Not.Null);

        // A copy moves as what it copies does, and a twin as seen in a mirror.
        rig = Walker();
        var copy = StudioBody.Duplicate(rig, Leg, name => name);
        Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[copy][2], Is.EqualTo(new Vector2i(2, -2)));
        var twin = StudioBody.Mirror(rig, Leg, name => name);
        Assert.Multiple(() =>
        {
            Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[twin][0], Is.EqualTo(new Vector2i(-1, -2)));
            Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[twin][2], Is.EqualTo(new Vector2i(2, -2)), "East shows what west did.");
            Assert.That(Frame(rig, 0).Get(twin + 1)!.Pixels, Is.Not.Null.And.Not.EqualTo(Sheet(13, 22, 5, 2)));
            Assert.That(Check(rig), Is.Null);
        });

        // Parts of a body with as many frames bring theirs along; of any other they don't.
        rig = Walker();
        var first = StudioBody.Graft(rig, StudioBody.Extract(Walker(), Leg), Torso);
        Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[first + 1][2], Is.EqualTo(new Vector2i(2, -2)));
        rig = Walker();
        Frame(rig, 0).Parts.Clear();
        rig.Animations[0].Frames.RemoveAt(1);
        first = StudioBody.Graft(rig, StudioBody.Extract(Walker(), Leg), Torso);
        Assert.That(BodyRigPose.Moves(rig, Frame(rig, 0))[first][2], Is.EqualTo(Vector2i.Zero));
        Assert.That(Check(rig), Is.Null);

        rig = Walker();
        StudioBody.Resize(rig, BodyRigRules.MaxCanvas);
        Assert.That(Check(rig), Is.Null);
        StudioBody.Resize(rig, BodyRigRules.FrameSize);
        Assert.That(BodyRigCodec.Encode(rig, false), Is.EqualTo(BodyRigCodec.Encode(Walker(), false)));

        // What was drawn anew moves with the part, unlike what only lists a move.
        var down = new[] { new Vector2i(0, 2), new Vector2i(0, 2), new Vector2i(0, 2), new Vector2i(0, 2) };
        StudioBody.Move(rig, StudioBody.Subtree(rig, Leg), down);
        Assert.That(Frame(rig, 0).Get(Foot)!.Pixels, Is.EqualTo(Sheet(13, 24, 5, 2)));
    }

    [Test]
    public void FramesAreAddedAndRemoved()
    {
        var rig = Body();
        Assert.That(StudioBody.AddFrame(rig, BodyRigTrigger.Walk, -1), Is.Zero);
        StudioBody.Pose(rig, Frame(rig, 0), Leg, new[] { Vector2i.One, Vector2i.One, Vector2i.One, Vector2i.One }, true);
        Assert.That(StudioBody.AddFrame(rig, BodyRigTrigger.Walk, -1), Is.EqualTo(1));
        Assert.That(Frame(rig, 1).Parts, Is.Empty, "From the standing body.");
        Assert.That(StudioBody.AddFrame(rig, BodyRigTrigger.Walk, 0), Is.EqualTo(1));
        Assert.That(Frame(rig, 1).Get(Leg)!.X, Is.All.EqualTo(1));
        StudioBody.Pose(rig, Frame(rig, 1), Leg, new[] { Vector2i.One, Vector2i.One, Vector2i.One, Vector2i.One }, true);
        Assert.That(Frame(rig, 0).Get(Leg)!.X, Is.All.EqualTo(1), "A copy is changed by itself.");
        for (var i = 0; i < 3; i++)
        {
            StudioBody.RemoveFrame(rig, BodyRigTrigger.Walk, 0);
        }

        Assert.That(rig.Animations, Is.Empty);
    }
}
