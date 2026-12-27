#nullable enable
using System;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Humanoid.Markings;
using NUnit.Framework;

namespace Content.Tests._WG.CharacterSize;

/// <summary>Profile dimensions, silhouette measurements and the boundaries of physical effects.</summary>
[TestFixture]
public sealed class CharacterSizeTest
{
    [TestCase(1.2f, false)]
    [TestCase(1.6f, true)]
    [TestCase(2.2f, true)]
    public void HeightAloneDecidesLockers(float height, bool tooTall)
    {
        var tall = CharacterSizeMetrics.Standard with { Height = height };
        Assert.That(tall.TooTallForLocker, Is.EqualTo(tooTall));
        Assert.That(tall.Imbalance, Is.InRange(0f, 0.08f));
        Assert.That((tall with { Width = height }).Imbalance, Is.Zero);
    }

    [TestCase(1.09f, null, null)]
    [TestCase(1.1f, "wg-size-taller", "wg-size-shorter")]
    [TestCase(1.3f, "wg-size-much-taller", "wg-size-much-shorter")]
    [TestCase(1.75f, "wg-size-towers", "wg-size-waist")]
    public void HeightIsRelative(float height, string? taller, string? shorter)
    {
        var average = CharacterSizeMetrics.Standard;
        var other = average with { Height = height };
        Assert.That(other.HeightDescription(average), Is.EqualTo(taller));
        Assert.That(average.HeightDescription(other), Is.EqualTo(shorter));
    }

    [TestCase(0.25f, 1f, 0.8f, 0.8f)]
    [TestCase(1f, 1f, 1f, 1f)]
    [TestCase(1.01f, 1f, 1f, 1.004f)]
    [TestCase(3f, 1.2f, 1.5f, 1.4f)]
    public void TracksAndCapacityAreBounded(float scale, float stomach, float print, float stride)
    {
        var metrics = new CharacterSizeMetrics(scale, scale, scale, scale);
        Assert.That(metrics.Stomach, Is.EqualTo(stomach).Within(0.0001f));
        Assert.That(metrics.Footprint, Is.EqualTo(print));
        Assert.That(metrics.Stride, Is.EqualTo(stride));
    }

    [TestCase(0.8f, 0.8f, SizeCategory.Tiny, 0.75f)]
    [TestCase(0.8f, 1f, SizeCategory.Small, 0.75f)]
    [TestCase(1f, 1f, SizeCategory.Average, 1f)]
    [TestCase(1.2f, 1.2f, SizeCategory.Large, 1.5f)]
    public void SlidersApplyOnce(float width, float height, SizeCategory category, float mass)
    {
        var metrics = BodyMeasurements.Standard.Scale(width, height);
        Assert.That(metrics.Area, Is.EqualTo(width * height).Within(0.0001f));
        Assert.That(metrics.Category, Is.EqualTo(category));
        Assert.That(metrics.Mass, Is.EqualTo(mass));
    }

    [TestCase(32, 2f, 2f, 2f, 2f)]
    [TestCase(32, 3f, 1.5f, 1.8f, 1.5f)]
    [TestCase(32, 0.8f, 2.5f, 1.6f, 2f)]
    [TestCase(32, 1.2f, 0.8f, 0.96f, 0.8f)]
    [TestCase(32, float.NaN, float.PositiveInfinity, 1f, 1f)]
    [TestCase(64, 2f, 2f, 1.2f, 1.2f)]
    [TestCase(64, 1.2f, 0.8f, 0.96f, 0.8f)]
    [TestCase(64, 0.1f, 0.1f, 0.8f, 0.8f)]
    public void SliderLimits(int canvas, float width, float height, float expectedWidth, float expectedHeight)
    {
        var body = BodyMeasurements.Standard with { Frame = new CharacterFrame(canvas, canvas) };
        var metrics = body.Scale(width, height);
        Assert.That(metrics.Width, Is.EqualTo(expectedWidth).Within(0.0001f));
        Assert.That(metrics.Height, Is.EqualTo(expectedHeight).Within(0.0001f));
        Assert.That(metrics.Area, Is.EqualTo(expectedWidth * expectedHeight).Within(0.0001f));
    }

    [Test]
    public void DoubleScaleMatchesDoubleResolution()
    {
        var large = new BodyMeasurements(4184, 4184, 32, 60);
        Assert.That(BodyMeasurements.Standard.Scale(2f, 2f), Is.EqualTo(large.Scale(1f, 1f)));
    }

    [TestCase(32)]
    [TestCase(64)]
    public void FacingBoundsAndDecoration(int side)
    {
        var body = new BodyRigData { Canvas = side };
        var pixels = new byte[BodyRigRules.SheetBytes(side)];
        body.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Pixels = pixels });
        for (var face = 0; face < 4; face++)
        {
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 16; y++)
                pixels[BodyRigRules.PixelIndex(side, face, x + face, y + face) + 3] = 255;
        }

        Assert.That(BodyRigSize.Dimensions(body), Is.EqualTo(new BodyMeasurements(512, 512, 8, 16)));
        var wings = new byte[pixels.Length];
        System.Array.Fill(wings, (byte) 255);
        body.Parts.Add(new BodyRigPart { Kind = BodyRigKind.None, Pixels = wings });
        var large = BodyRigSize.Dimensions(body).Scale(1, 1);
        Assert.That(large.Area, Is.GreaterThan(3f));
        Assert.That(large.Bulk, Is.LessThan(1f));
    }

    [TestCase(32, 32, 2f, 2f)]
    [TestCase(48, 40, 64f / 48, 1.6f)]
    [TestCase(64, 32, 1.2f, 1.5f)]
    [TestCase(32, 64, 1.44f, 1.2f)]
    [TestCase(64, 64, 1.2f, 1.2f)]
    public void OnlyDrawnSpansLimitCustomScaling(int width, int height, float maxWidth, float maxHeight)
    {
        var rig = new BodyRigData { Canvas = 64 };
        var pixels = new byte[BodyRigRules.SheetBytes(64)];
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Pixels = pixels });
        for (var face = 0; face < 2; face++)
        {
            var x = face * (64 - width);
            var y = face * (64 - height);
            pixels[BodyRigRules.PixelIndex(64, face, x, y) + 3] = 255;
            pixels[BodyRigRules.PixelIndex(64, face, x + width - 1, y + height - 1) + 3] = 255;
        }

        var frame = CharacterFrame.For(rig, null);
        Assert.That(frame, Is.EqualTo(new CharacterFrame(width, height)));
        Assert.That(CharacterScale.Clamp(2f, 2f, frame), Is.EqualTo((maxWidth, maxHeight)));
        var measured = BodyRigSize.Dimensions(rig);
        Assert.That(measured.Scale(2f, 2f), Is.EqualTo(measured.Scale((maxWidth, maxHeight))));
    }

    [Test]
    public void TemporaryDecorationsLimitRenderingWithoutChangingPhysicalSize()
    {
        var rig = new BodyRigData { Canvas = 64 };
        var pixels = new byte[BodyRigRules.SheetBytes(64)];
        pixels[3] = 255;
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Pixels = pixels });
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.None, Pixels = new byte[pixels.Length] });
        var pose = new BodyRigFrame();
        var wings = new byte[pixels.Length];
        wings[BodyRigRules.PixelIndex(64, 0, 63, 0) + 3] = 100;
        pose.Ensure(1).Pixels = wings;
        rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Frames = { pose } });

        var measured = BodyRigSize.Dimensions(rig);
        Assert.That(measured.Frame, Is.EqualTo(new CharacterFrame(64, 32)));
        Assert.That(measured.Width, Is.EqualTo(1));
        Assert.That(measured.Pixels, Is.EqualTo(1));
    }

    [Test]
    public void PreviewReusesOnlyUnscaledMeasurements()
    {
        var rig = new BodyRigData();
        var pixels = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
        pixels[3] = 255;
        rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Pixels = pixels });
        var normal = BodyRigSize.Preview(rig, (1f, 1f));
        Assert.That(BodyRigSize.Preview(rig, (2f, 2f)).Area, Is.EqualTo(normal.Area * 4f));

        var edited = rig.Clone();
        edited.Parts[0].Pixels[7] = 255;
        Assert.That(BodyRigSize.Preview(edited, (1f, 1f)).Area, Is.EqualTo(normal.Area * 2f));
    }

    [Test]
    public void OnlyWidthDecidesVents()
    {
        var tall = new CharacterSizeMetrics(2, 2, 1, 2);
        var wide = new CharacterSizeMetrics(2, 2, 2, 1);
        Assert.That(tall.FitsVent, Is.True);
        Assert.That(wide.FitsVent, Is.False);
    }

    [TestCase(0.2f, 1f, 0.95f, 1.2f, 1f, 0.9f)]
    [TestCase(0.43f, 1f, 0.95f, 1.2f, 1f, 0.9f)]
    [TestCase(0.64f, 1f, 0.975f, 1.1f, 1f, 0.95f)]
    [TestCase(0.86f, 1f, 1f, 1f, 1f, 1f)]
    [TestCase(1f, 1f, 1f, 1f, 1f, 1f)]
    [TestCase(1.5f, 1.06f, 1.05f, 0.91f, 1.1f, 1.1f)]
    [TestCase(2f, 1.12f, 1.1f, 0.82f, 1.2f, 1.2f)]
    [TestCase(12f, 1.2f, 1.1f, 0.7f, 1.2f, 1.2f)]
    public void MassEffectsAreBounded(float bulk, float stamina, float slip, float burden, float push, float fall)
    {
        var metrics = CharacterSizeMetrics.Standard with { Bulk = bulk };
        Assert.That(metrics.Stamina, Is.EqualTo(stamina).Within(0.0001f));
        Assert.That(metrics.SlipMomentum, Is.EqualTo(slip).Within(0.0001f));
        Assert.That(metrics.Burden, Is.EqualTo(burden).Within(0.0001f));
        Assert.That(metrics.Haul, Is.EqualTo(bulk < 1f ? burden : 1f / metrics.Mass).Within(0.0001f));
        Assert.That(metrics.ObjectPush, Is.EqualTo(push).Within(0.0001f));
        Assert.That(metrics.FallImpact, Is.EqualTo(fall).Within(0.0001f));
    }

    /// <summary>A slightly slim body is ordinary; below that, every small-body trade-off grows smoothly with no step.</summary>
    [Test]
    public void SmallBodiesShrinkSmoothly()
    {
        var slim = BodyMeasurements.Standard.Scale(0.9f, 0.97f);
        Assert.That(slim.Mass, Is.EqualTo(0.75f), "Physical weight still goes in quarter steps.");
        Assert.That(slim.Shrink, Is.Zero);
        Assert.That((slim.Burden, slim.Haul, slim.Appetite, slim.Needs, slim.Stamina, slim.Stomach, slim.Resistance),
            Is.EqualTo((1f, 1f, 1f, 1f, 1f, 1f, 0f)));

        var smallest = BodyMeasurements.Standard.Scale(0.8f, 0.8f);
        Assert.That(smallest.Shrink, Is.EqualTo(1f).Within(0.0001f));
        Assert.That(smallest.Burden, Is.EqualTo(1.1f).Within(0.0001f));
        Assert.That(smallest.Appetite, Is.EqualTo(0.875f).Within(0.0001f));
        Assert.That(smallest.Resistance, Is.EqualTo(-0.0375f).Within(0.0001f));
        Assert.That(smallest.Bodyweight, Is.EqualTo(0.75f).Within(0.0001f));
        Assert.That(slim.Bodyweight, Is.EqualTo(1f));
        Assert.That(BodyMeasurements.Standard.Scale(2f, 2f).Bodyweight, Is.EqualTo(8f / 3f).Within(0.0001f));

        var last = 1f;
        for (var size = 0.95f; size >= 0.8f; size -= 0.01f)
        {
            var burden = BodyMeasurements.Standard.Scale(size, size).Burden;
            Assert.That(burden - last, Is.InRange(0f, 0.02f), $"Gear slowdown jumps at {size:P0}.");
            last = burden;
        }
    }

    /// <summary>Density changes weight and upkeep, and nothing that decides a fight.</summary>
    [TestCase(0.8f)]
    [TestCase(1.2f)]
    public void DensityDecidesNoFight(float density)
    {
        foreach (var scale in new[] { 0.8f, 1f, 1.4f, 2f })
        {
            var size = BodyMeasurements.Standard.Scale(scale, scale);
            var dense = size with { Density = density };
            Assert.That(dense.Mass, Is.EqualTo(Math.Min(3f, size.Mass * density)).Within(0.0001f));
            Assert.That(dense.Appetite / size.Appetite, Is.EqualTo(1f + (density - 1f) * 0.5f).Within(0.0001f));
            Assert.That(dense.FallImpact - size.FallImpact, Is.EqualTo((density - 1f) * 0.2f).Within(0.0001f));
            Assert.That((dense.Stamina, dense.Reach, dense.Resistance, dense.Bodyweight, dense.Burden, dense.Bleeding, dense.Agility),
                Is.EqualTo((size.Stamina, size.Reach, size.Resistance, size.Bodyweight, size.Burden, size.Bleeding, size.Agility)));
            Assert.That(dense.Radius(0.35f), Is.EqualTo(size.Radius(0.35f)));
            Assert.That((dense.Needs, dense.Haul, dense.HungerSpeed(true)), Is.EqualTo((size.Needs, size.Haul, size.HungerSpeed(true))));
        }
    }

    [Test]
    public void DensityIsLimitedAndStored()
    {
        Assert.That(WGBodyDensity.Validate(50f), Is.EqualTo(WGBodyDensity.Maximum));
        Assert.That(WGBodyDensity.Validate(-1f), Is.EqualTo(WGBodyDensity.Minimum));
        Assert.That(WGBodyDensity.Validate(float.NaN), Is.EqualTo(1f));
        Assert.That(WGBodyDensity.ToStored(1f), Is.Null, "An ordinary character is stored as before.");
        var stored = WGBodyDensity.ToStored(1.1f);
        Assert.That(stored, Is.Not.Null);
        Assert.That(WGBodyDensity.FromStored(new[] { "TattooA@#FFFFFFFF", stored! }), Is.EqualTo(1.1f).Within(0.0001f));
        Assert.That(WGBodyDensity.FromStored(new[] { "wg-density:900" }), Is.EqualTo(WGBodyDensity.Maximum));
        Assert.That(WGBodyDensity.FromStored(new[] { "TattooA@#FFFFFFFF", "wg-density:x" }), Is.EqualTo(1f));
        Assert.That(Marking.ParseFromDbString(stored!), Is.Null, "A build without density skips the entry.");
    }

    [Test]
    public void ExtremesStayPlayable()
    {
        var giant = new BodyMeasurements(16384, 16384, 64, 64).Scale(1.2f, 1.2f);
        Assert.That(giant.Mass, Is.InRange(2.9f, 3f));
        Assert.That(giant.Growth, Is.EqualTo(1f));
        Assert.That(giant.Agility, Is.InRange(0.9f, 1f));
        Assert.That(giant.Effort, Is.InRange(1f, 1.6f));
        Assert.That(BodyMeasurements.Standard.Scale(float.NaN, 0), Is.EqualTo(CharacterSizeMetrics.Standard));
    }

    [TestCase(0.8f, 0f, 0.875f, 0.875f, 1f, 1f)]
    [TestCase(1f, 0f, 1f, 1f, 1f, 1f)]
    [TestCase(1.4f, 0.6f, 1.3f, 1.12f, 0.94f, 0.88f)]
    [TestCase(2f, 1f, 1.5f, 1.2f, 0.9f, 0.8f)]
    public void CostsGrowToTheLargestFrame(float scale, float growth, float appetite, float air, float peckish, float starving)
    {
        var metrics = BodyMeasurements.Standard.Scale(scale, scale);
        Assert.That(metrics.Growth, Is.EqualTo(growth).Within(0.0001f));
        Assert.That(metrics.Appetite, Is.EqualTo(appetite).Within(0.0001f));
        Assert.That(metrics.Needs, Is.EqualTo(air).Within(0.0001f));
        Assert.That(metrics.HungerSpeed(false), Is.EqualTo(peckish).Within(0.0001f));
        Assert.That(metrics.HungerSpeed(true), Is.EqualTo(starving).Within(0.0001f));
    }

    [TestCase(0.8f, 0.35f, 1f)]
    [TestCase(1f, 0.35f, 1f)]
    [TestCase(1.4f, 0.35f, 1.135f)]
    [TestCase(2f, 0.35f, 1.2571f)]
    [TestCase(2f, 0.42f, 1.1643f)]
    [TestCase(2f, 0.28f, 1.315f)]
    public void ToughnessFollowsTheTarget(float scale, float species, float toughness)
    {
        var metrics = BodyMeasurements.Standard.Scale(scale, scale);
        Assert.That(CharacterSizeMetrics.Toughness(metrics.Radius(species), species), Is.EqualTo(toughness).Within(0.0001f));
    }

    [TestCase(0.8f, 1f, 1f)]
    [TestCase(1f, 1f, 1f)]
    [TestCase(1.4f, 1.12f, 1.06f)]
    [TestCase(2f, 1.2f, 1.1f)]
    public void LargeBodiesReachFurtherAndBleedFaster(float scale, float reach, float bleeding)
    {
        var metrics = BodyMeasurements.Standard.Scale(scale, scale);
        var toughness = CharacterSizeMetrics.Toughness(metrics.Radius(0.35f), 0.35f);
        Assert.That(metrics.Reach, Is.EqualTo(reach).Within(0.0001f));
        Assert.That(metrics.Bleeding, Is.EqualTo(bleeding).Within(0.0001f));
        // A larger body still outlasts a usual one bleeding from the same wounds.
        Assert.That(toughness / metrics.Bleeding, Is.GreaterThanOrEqualTo(1f));
    }

    [TestCase(2, 71f, 71f, 2)]
    [TestCase(2, 124f, 71f, 2)]
    [TestCase(2, 124.25f, 71f, 1)]
    [TestCase(2, 190f, 71f, 1)]
    [TestCase(1, 190f, 71f, 1)]
    [TestCase(2, 190f, 0f, 2)]
    public void MuchLargerCarriersUseOneHand(int required, float carrier, float patient, int hands)
    {
        Assert.That(CharacterSizeMetrics.CarryHands(required, carrier, patient), Is.EqualTo(hands));
    }
}
