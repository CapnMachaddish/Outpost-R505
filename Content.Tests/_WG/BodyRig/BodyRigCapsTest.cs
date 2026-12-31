using System;
using System.Collections.Generic;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;
using Robust.Shared.Network;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.Tests._WG.BodyRig;

/// <summary>The limits of ordinary accounts and of those that may have more animation, and what a frame shows again.</summary>
[TestFixture]
[TestOf(typeof(BodyRigCaps))]
public sealed class BodyRigCapsTest
{
    private static readonly BodyRigRules.Limits Ordinary = BodyRigRules.Limits.Default;
    private static readonly BodyRigRules.Limits Raised = Ordinary with { Raised = true };

    private static byte[] Sheet(int left, int top, int width, int height)
    {
        var sheet = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = top; y < top + height; y++)
            {
                for (var x = left; x < left + width; x++)
                {
                    sheet.AsSpan(BodyRigRules.PixelIndex(BodyRigRules.FrameSize, f, x, y), 4).Fill(200);
                }
            }
        }

        return sheet;
    }

    /// <summary>A torso with decorations on it that wear nothing, for loops.</summary>
    private static BodyRigData Body(int decorations = 1)
    {
        var rig = new BodyRigData();
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Pixels = Sheet(8, 8, 12, 12) });
        for (var i = 0; i < decorations; i++)
        {
            rig.Parts.Add(new BodyRigPart { Parent = 0, Pixels = Sheet(20, 8 + i, 4, 3) });
        }

        return rig;
    }

    private static BodyRigAnimation Animation(BodyRigTrigger trigger, int frames, string name = "", int part = -1)
    {
        var animation = new BodyRigAnimation { Trigger = trigger, Name = name, Part = part };
        for (var i = 0; i < frames; i++)
        {
            animation.Frames.Add(new BodyRigFrame());
        }

        return animation;
    }

    /// <summary>Bodies just over each of the ordinary limits, by what the error is for those who may not have it.</summary>
    private static IEnumerable<TestCaseData> Over()
    {
        yield return new TestCaseData("wg-body-rig-error-frames", (Action<BodyRigData>) (rig =>
            rig.Animations.Add(Animation(BodyRigTrigger.Walk, 9)))).SetName("Frames");
        yield return new TestCaseData("wg-body-rig-error-loops", (Action<BodyRigData>) (rig =>
        {
            for (var i = 0; i < 7; i++)
            {
                rig.Animations.Add(Animation(BodyRigTrigger.Loop, 1, $"Loop {i}", 1));
            }
        })).SetName("Loops");
        yield return new TestCaseData("wg-body-rig-error-total-frames", (Action<BodyRigData>) (rig =>
        {
            rig.Animations.Add(Animation(BodyRigTrigger.Walk, 8));
            for (var i = 0; i < 8; i++)
            {
                rig.Animations.Add(Animation(BodyRigTrigger.Pose, 8, $"Pose {i}"));
            }
        })).SetName("Total frames");
        yield return new TestCaseData("wg-body-rig-error-total-loop-frames", (Action<BodyRigData>) (rig =>
        {
            for (var i = 0; i < 5; i++)
            {
                rig.Animations.Add(Animation(BodyRigTrigger.Loop, 7, $"Loop {i}", 1));
            }
        })).SetName("Loop frames");
        yield return new TestCaseData("wg-body-rig-error-redrawn", (Action<BodyRigData>) (rig =>
        {
            for (var a = 0; a < 7; a++)
            {
                var pose = Animation(BodyRigTrigger.Pose, 8, $"Pose {a}");
                foreach (var frame in pose.Frames)
                {
                    for (var part = 1; part < 4; part++)
                    {
                        frame.Ensure(part).Pixels = Sheet(20, 9, 3, 3);
                    }
                }

                rig.Animations.Add(pose);
            }
        })).SetName("Redrawn");
    }

    [Test]
    [TestCaseSource(nameof(Over))]
    public void OnlyRaisedAccountsHaveMore(string error, Action<BodyRigData> add)
    {
        var rig = Body(3);
        add(rig);
        Assert.That(BodyRigRules.Validate(rig.Clone(), Ordinary), Is.EqualTo(error), "An ordinary account may not have it.");
        Assert.That(BodyRigRules.Validate(rig.Clone(), Raised), Is.Null, "A listed one may.");
        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Widest), Is.Null, "Whoever has it can be seen.");
        Assert.That(BodyRigCaps.Ordinary.IsExceededBy(rig), Is.True, "It is known for one of theirs.");
        Assert.That(BodyRigCaps.Raised.IsExceededBy(rig), Is.False, "It is within theirs.");

        var bytes = BodyRigCodec.Encode(rig, BodyRigForm.Packed);
        Assert.That(BodyRigCodec.Unpack(bytes, Raised.Caps, out _), Is.Not.Null, "It is read from a listed account.");
        // What the reader doesn't count, the check after it does.
        var read = BodyRigCodec.Unpack(bytes, Ordinary.Caps, out var refused);
        Assert.That(read == null ? refused : BodyRigRules.Validate(read, Ordinary), Is.EqualTo(error), "It is refused from another.");
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigTestPixels.Read), Is.Not.Null, "Every client reads it.");
    }

    [Test]
    public void RaisedAccountsHaveLimitsToo()
    {
        var rig = Body();
        rig.Animations.Add(Animation(BodyRigTrigger.Walk, BodyRigCaps.Raised.Frames + 1));
        Assert.That(BodyRigRules.Validate(rig.Clone(), Raised), Is.EqualTo("wg-body-rig-error-frames"), "One frame too many.");
        Assert.That(BodyRigCodec.Decode(BodyRigCodec.Encode(rig, true), BodyRigTestPixels.Read), Is.Null, "No client reads it.");

        // Settings lower what others have and leave these alone, but what is off is off.
        Assert.That((Ordinary with { MaxFrames = 4, MaxLoops = 2, MaxPoses = 99 }).Caps, Is.EqualTo(BodyRigCaps.Ordinary with { Frames = 4, Loops = 2 }),
            "Settings only lower the caps.");
        Assert.That((Raised with { MaxFrames = 4, MaxLoops = 2 }).Caps, Is.EqualTo(BodyRigCaps.Raised), "They don't lower these.");
        Assert.That((Raised with { MaxFrames = 0, MaxLoops = 0, MaxPoses = 0 }).Caps, Is.EqualTo(BodyRigCaps.Raised with { Frames = 0, Poses = 0, Loops = 0 }),
            "Animations are off for everybody.");
        Assert.That(BodyRigRules.Limits.Default.Raised, Is.False, "Nobody has it without being listed.");
    }

    [Test]
    public void PackedBodiesComeBack()
    {
        var rig = Body(2);
        var walk = Animation(BodyRigTrigger.Walk, 2);
        walk.Frames[1].Ensure(1).Pixels = Sheet(0, 0, 32, 32);
        walk.Frames[0].Ensure(1).Pixels = Sheet(31, 31, 1, 1);
        rig.Animations.Add(walk);
        Assert.That(BodyRigRules.Validate(rig, Ordinary), Is.Null, "It is a good body.");
        var packed = BodyRigCodec.Encode(rig, BodyRigForm.Packed);
        var raw = BodyRigCodec.Encode(rig, BodyRigForm.Raw);
        Assert.That(packed, Has.Length.LessThan(raw.Length / 2), "What is empty takes no room.");
        var read = BodyRigCodec.Unpack(packed, Ordinary.Caps, out var error);
        Assert.That(error, Is.Null, "Nothing is wrong with it.");
        Assert.That(BodyRigCodec.Encode(read!, BodyRigForm.Raw), Is.EqualTo(raw), "Nothing is lost, so its hash is the same.");

        // Only packed bytes are taken from a client: no PNG of theirs is ever decoded.
        Assert.That(BodyRigCodec.Unpack(BodyRigCodec.Encode(rig, BodyRigForm.Png), Raised.Caps, out _), Is.Null, "PNGs aren't taken.");
        Assert.That(BodyRigCodec.Unpack(raw, Raised.Caps, out _), Is.Null, "Nor are raw sheets.");
        Assert.That(BodyRigCodec.Unpack(null, Raised.Caps, out _), Is.Null, "Nor nothing.");
        for (var length = 0; length < packed.Length; length += 5)
        {
            Assert.That(BodyRigCodec.Unpack(packed.AsSpan(0, length).ToArray(), Raised.Caps, out _), Is.Null, $"Cut at {length}.");
        }

        var random = new Random(3);
        for (var i = 0; i < 2000; i++)
        {
            var spoilt = (byte[]) packed.Clone();
            spoilt[random.Next(6, spoilt.Length)] = (byte) random.Next(256);
            Assert.DoesNotThrow(() => BodyRigCodec.Unpack(spoilt, Ordinary.Caps, out _), "Bad bytes are refused, not thrown over.");
        }

        // Too long for the account, nothing of it is read.
        var huge = new byte[BodyRigCodec.MostBytes(Ordinary.Caps) + 1];
        Array.Copy(packed, huge, packed.Length);
        Assert.That(BodyRigCodec.Unpack(huge, Ordinary.Caps, out error), Is.Null, "It is too large.");
        Assert.That(error, Is.EqualTo("wg-body-rig-error-size"), "It is told that.");
    }

    [Test]
    public void OnlySignedInAccountsAreListed()
    {
        var id = new NetUserId(new Guid("11111111-2222-3333-4444-555555555555"));
        var list = $" Somebody , {id.UserId},,Other";
        Assert.Multiple(() =>
        {
            Assert.That(ServerBodyRigSystem.Lists(list, id, "x", LoginType.LoggedIn), Is.True, "By id.");
            Assert.That(ServerBodyRigSystem.Lists(list, default, "somebody", LoginType.LoggedIn), Is.True, "By name, whatever the case.");
            Assert.That(ServerBodyRigSystem.Lists(list, default, "Some", LoginType.LoggedIn), Is.False, "Not by a part of a name.");
            Assert.That(ServerBodyRigSystem.Lists(list, default, "x", LoginType.LoggedIn), Is.False, "Not listed.");
            Assert.That(ServerBodyRigSystem.Lists("", id, "", LoginType.LoggedIn), Is.False, "Nobody is listed.");
            Assert.That(ServerBodyRigSystem.Lists(list, id, "Somebody", LoginType.Guest), Is.False, "A guest picks their name.");
            Assert.That(ServerBodyRigSystem.Lists(list, id, "Somebody", LoginType.GuestAssigned), Is.False, "And the id goes by that name.");
        });
    }

    /// <summary>The last anchor that says whether an item shows decides; one that must be seen is never hidden from every side.</summary>
    [Test]
    public void FramesShowWhatTheBodyHides()
    {
        var rig = Body();
        var standing = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Hidden = true };
        var shows = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Shows = new[] { true, false, false, false } };
        var hides = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Hides = new[] { true, false, false, false } };

        bool Hidden(BodyRigAnchorSlot slot, int facing, params BodyRigAnchor[] anchors)
        {
            return BodyRigPlace.Of(rig, slot, facing, new List<BodyRigAnchor>(anchors)).Hidden;
        }

        Assert.Multiple(() =>
        {
            Assert.That(Hidden(BodyRigAnchorSlot.Head, 0, standing), Is.True, "The standing body hides it.");
            Assert.That(Hidden(BodyRigAnchorSlot.Head, 0, standing, null), Is.True, "So does a frame that says nothing.");
            Assert.That(Hidden(BodyRigAnchorSlot.Head, 0, standing, shows), Is.False, "This frame shows it.");
            Assert.That(Hidden(BodyRigAnchorSlot.Head, 1, standing, shows), Is.True, "In that facing only.");
            Assert.That(Hidden(BodyRigAnchorSlot.Head, 0, standing, shows, hides), Is.True, "The last one decides.");
            Assert.That(Hidden(BodyRigAnchorSlot.Head, 0, null, hides, shows), Is.False, "The last one decides.");
        });

        // A weapon is hidden from some sides at most, as before.
        var back = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Hides = new[] { true, true, true, false } };
        var last = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Hides = new[] { false, false, false, true } };
        var swap = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back, Hides = new[] { false, false, false, true }, Shows = new[] { true, false, false, false } };
        Assert.Multiple(() =>
        {
            Assert.That(Hidden(BodyRigAnchorSlot.Back, 1, back), Is.True, "It is seen from one side.");
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                Assert.That(Hidden(BodyRigAnchorSlot.Back, f, back, last), Is.False, $"Hidden from all sides between them, so not at all: {f}.");
                Assert.That(Hidden(BodyRigAnchorSlot.Back, f, back, swap), Is.EqualTo(f != 0), $"Shown from another side: {f}.");
            }
        });
    }

    [Test]
    public void ShowingIsStoredOnlyWhenUsed([Values] bool png)
    {
        var rig = Body();
        rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Hidden = true, Shows = new[] { true, true, true, true } });
        var walk = Animation(BodyRigTrigger.Walk, 1);
        walk.Frames[0].EnsureAnchor(BodyRigAnchorSlot.Head).X[0] = 2;
        rig.Animations.Add(walk);
        Assert.That(BodyRigRules.Validate(rig, Ordinary), Is.Null, "It is a good body.");
        Assert.That(rig.Anchors[0].ShowsAny, Is.False, "The standing body has nothing to show again.");
        Assert.That(BodyRigCodec.Encode(rig, png)[4], Is.EqualTo(8), "Without it, a body is stored as before.");

        var anchor = walk.Frames[0].Anchors[0];
        anchor.Shows = new[] { true, true, false, true };
        anchor.Hides[1] = true;
        Assert.That(BodyRigRules.Validate(rig, Ordinary), Is.Null, "It is a good body.");
        Assert.That(anchor.Shows, Is.EqualTo(new[] { true, false, false, true }), "It can't be shown where it is hidden.");
        var bytes = BodyRigCodec.Encode(rig, png);
        Assert.That(bytes[4], Is.EqualTo(13), "It needs the new version.");
        var read = BodyRigCodec.Decode(bytes, BodyRigTestPixels.Read)!;
        Assert.That(read.Animations[0].Frames[0].Anchors[0].Shows, Is.EqualTo(anchor.Shows), "It is read again.");
        Assert.That(BodyRigCodec.Encode(read, false), Is.EqualTo(BodyRigCodec.Encode(rig, false)), "Nothing is lost.");

        // A frame that only shows an item isn't an empty one.
        var only = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Head, Shows = new[] { false, false, true, false } };
        Assert.That(only.IsEmpty, Is.False, "It does something.");
        only.Mirror();
        Assert.That(only.Shows, Is.EqualTo(new[] { false, false, false, true }), "It is mirrored too.");
        Assert.That(only.Clone().Shows, Is.EqualTo(only.Shows), "A copy has it.");
    }
}
