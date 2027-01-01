#nullable enable
using Content.Shared._WG.CharacterSize;
using System;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Part;
using Content.Shared.Inventory;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>What the size and make-up of a body come to in play.</summary>
[TestFixture]
[TestOf(typeof(BodyRigSize))]
public sealed class BodyRigSizeTest
{
    private static BodyRigPart Part(BodyRigKind kind, int pixels, int from = 0)
    {
        var part = new BodyRigPart { Kind = kind, Pixels = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)] };
        for (var i = from; i < from + pixels; i++)
        {
            part.Pixels[i * 4 + 3] = 255;
        }

        return part;
    }

    [TestCase(BodyRigKind.Head)]
    [TestCase(BodyRigKind.Torso)]
    public void CoreArtworkCountsButUnrelatedDecorationsDoNot(BodyRigKind kind)
    {
        var rig = new BodyRigData();
        var root = Part(BodyRigKind.None, 64);
        var core = Part(kind, 0);
        core.Parent = 0;
        var decoration = Part(BodyRigKind.None, 64, 128);
        decoration.Parent = 0;
        rig.Parts.AddRange(new[] { root, core, decoration });

        var size = BodyRigSize.Dimensions(rig);
        Assert.That(size.Pixels, Is.EqualTo(128));
        Assert.That(size.Solid, Is.EqualTo(64));
        Assert.That(size.Width, Is.Positive);
        Assert.That(size.Height, Is.Positive);
    }

    /// <summary>A human's size changes nothing, and what it does change comes in steps between two limits.</summary>
    [TestCase(1046, 0.35f, 0.35f, 1f)]
    [TestCase(1190, 0.35f, 0.35f, 1.25f)]
    [TestCase(240, 0.35f, 0.2625f, 0.5f)]
    [TestCase(2200, 0.35f, 0.5075f, 2.094f)]
    [TestCase(16384, 0.35f, 0.65f, 2.932f)]
    // A species keeps what it has over a human, or has not, and none is hit in less than the least.
    [TestCase(1046, 0.48f, 0.48f, 1f)]
    [TestCase(240, 0.48f, 0.36f, 0.5f)]
    [TestCase(16384, 0.48f, 0.65f, 2.932f)]
    [TestCase(1046, 0.28f, 0.28f, 1f)]
    [TestCase(240, 0.28f, 0.25f, 0.5f)]
    [TestCase(240, 0.2f, 0.2f, 0.5f)]
    public void SizeComesInSteps(int pixels, float species, float radius, float mass)
    {
        var metrics = new BodyMeasurements(pixels, pixels, 16, 30).Scale(1, 1);
        Assert.That(metrics.Radius(species), Is.EqualTo(radius).Within(0.001f));
        Assert.That(metrics.Mass, Is.EqualTo(mass).Within(0.001f));
    }

    /// <summary>Parts drawn over one another don't make a body larger, and it keeps its size without its art.</summary>
    [Test]
    public void OverlapCountsOnce()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Part(BodyRigKind.Torso, 300));
        rig.Parts.Add(Part(BodyRigKind.Arm, 300));
        rig.Parts.Add(Part(BodyRigKind.Leg, 100, 250));
        Assert.That(BodyRigSize.Dimensions(rig).Pixels, Is.EqualTo(350));

        BodyRigSize.Measure(rig);
        foreach (var part in rig.Parts)
        {
            part.Pixels = Array.Empty<byte>();
        }

        Assert.That(BodyRigSize.Dimensions(rig).Pixels, Is.EqualTo(350));
        Assert.That(BodyRigSize.Area(rig.Parts[2]), Is.EqualTo(100));
    }

    /// <summary>A pixel less than half opaque is no part of a body's size.</summary>
    [Test]
    public void FaintPixelsDontCount()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Part(BodyRigKind.Torso, 300));
        for (var i = 300; i < 900; i++)
        {
            rig.Parts[0].Pixels[i * 4 + 3] = BodyRigRules.SolidAlpha - 1;
        }

        Assert.That(BodyRigSize.Dimensions(rig).Pixels, Is.EqualTo(300));
        Assert.That(BodyRigSize.Area(rig.Parts[0]), Is.EqualTo(300));
    }

    /// <summary>A body is as large as the largest it is seen at while it moves; a pose dropped for that doesn't count.</summary>
    [TestCase(BodyRigTrigger.Walk, false, 900)]
    [TestCase(BodyRigTrigger.Loop, false, 900)]
    [TestCase(BodyRigTrigger.Pose, true, 900)]
    [TestCase(BodyRigTrigger.Pose, false, 100)]
    public void FramesCount(BodyRigTrigger trigger, bool stays, int area)
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Part(BodyRigKind.Torso, 100));
        var frame = new BodyRigFrame();
        frame.Ensure(0).Pixels = Part(BodyRigKind.Torso, 900).Pixels;
        rig.Animations.Add(new BodyRigAnimation { Trigger = trigger, Stays = stays, Part = trigger == BodyRigTrigger.Loop ? 0 : -1, Frames = { frame } });
        Assert.That(BodyRigSize.Dimensions(rig).Pixels, Is.EqualTo(area));
    }

    /// <summary>The walk of a pose counts as the standing body's does.</summary>
    [Test]
    public void WalksOfPosesCount()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Part(BodyRigKind.Torso, 100));
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Stays = true, Frames = { new BodyRigFrame() } });
        var frame = new BodyRigFrame();
        frame.Ensure(0).Pixels = Part(BodyRigKind.Torso, 900).Pixels;
        rig.Animations.Add(new BodyRigAnimation { Pose = 0, Frames = { frame } });
        Assert.That(BodyRigSize.Dimensions(rig).Pixels, Is.EqualTo(900), "The largest frame of the walk counts.");
    }

    /// <summary>A human needs and carries what it always did; a large body needs more, and a small one carries less.</summary>
    [TestCase(1f, 1f, 1f, 1f)]
    [TestCase(2f, 1.12f, 1.3f, 0.82f)]
    [TestCase(0.43f, 0.75f, 0.75f, 1.2f)]
    public void SizeIsPaidFor(float size, float needs, float appetite, float burden)
    {
        var metrics = CharacterSizeMetrics.Standard with { Bulk = size };
        Assert.That(metrics.Needs, Is.EqualTo(needs).Within(0.0001f));
        Assert.That(metrics.Appetite, Is.EqualTo(appetite).Within(0.0001f));
        Assert.That(metrics.Burden, Is.EqualTo(burden).Within(0.0001f));
    }

    [TestCase(BodyRigKind.Arm, 64, 1f, 1f)]
    [TestCase(BodyRigKind.Arm, 40, 0.8f, 1f)]
    [TestCase(BodyRigKind.Arm, 20, 0.6f, 1f)]
    [TestCase(BodyRigKind.Arm, 400, 1.5f, 1.5f)]
    [TestCase(BodyRigKind.Leg, 200, 1.25f, 1.25f)]
    [TestCase(BodyRigKind.Torso, 4000, 1f, 1f)]
    [TestCase(BodyRigKind.Head, 10, 1f, 1f)]
    public void LimbsAreAsToughAsTheyAreLarge(BodyRigKind kind, int pixels, float size, float toughness)
    {
        Assert.That(BodyRigSize.LimbSize(Part(kind, pixels)), Is.EqualTo(size));
        Assert.That(BodyRigSize.Toughness(Part(kind, pixels)), Is.EqualTo(toughness), "A small limb takes as much as a human's.");
    }

    /// <summary>Without a head nothing goes on it; but a mask, glasses and a headset do, as it breathes, sees and hears.</summary>
    [Test]
    public void SlotsAreClosed()
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Part(BodyRigKind.Torso, 300));
        var closed = BodyRigSize.ClosedSlots(rig);
        Assert.That(closed.HasFlag(SlotFlags.HEAD | SlotFlags.BALACLAVA | SlotFlags.ARMBANDLEFT), Is.True);
        Assert.That(closed & (SlotFlags.MASK | SlotFlags.EYES | SlotFlags.EARS), Is.EqualTo(SlotFlags.NONE));

        rig.Parts.Add(Part(BodyRigKind.Head, 100));
        rig.Parts.Add(Part(BodyRigKind.Arm, 100));
        rig.Parts[^1].Side = BodyRigSide.Left;
        Assert.That(BodyRigSize.ClosedSlots(rig), Is.EqualTo(SlotFlags.ARMBANDRIGHT));
    }

    /// <summary>A part is protected by what it is drawn in.</summary>
    [Test]
    public void ArmorProtectsWhatWearsIt()
    {
        Assert.That(BodyRigSize.Protects(BodyRigWear.None), Is.Empty);
        Assert.That(BodyRigSize.Protects(BodyRigWear.Under), Is.EqualTo(new[] { BodyPartType.Torso }));
        Assert.That(BodyRigSize.Protects(BodyRigWear.LLeg), Is.EqualTo(new[] { BodyPartType.Leg }));
        Assert.That(BodyRigSize.Protects(BodyRigWear.Wrap), Is.EqualTo(new[] { BodyPartType.Torso, BodyPartType.Leg }));

        var leg = Part(BodyRigKind.Leg, 100);
        leg.Side = BodyRigSide.Left;
        BodyPartType[]? Leg(BodyRigWear wear, string slot)
        {
            leg.WearAll(wear);
            return BodyRigSize.Protects(leg, BodyRigRules.WarpedIndex(slot));
        }

        Assert.That(Leg(BodyRigWear.LLeg, "outerClothing"), Is.Null, "It goes by what it is.");
        Assert.That(Leg(BodyRigWear.Under, "outerClothing"), Is.Null);
        Assert.That(Leg(BodyRigWear.LArm, "outerClothing"), Is.Null);
        Assert.That(Leg(BodyRigWear.None, "outerClothing"), Is.Empty);
        Assert.That(Leg(BodyRigWear.LFoot, "jumpsuit"), Is.Empty, "A uniform has nothing on feet, so the leg is bare.");
        Assert.That(Leg(BodyRigWear.LLeg, "gloves"), Is.Null, "Gloves have nothing on legs, however it is dressed.");
    }
}
