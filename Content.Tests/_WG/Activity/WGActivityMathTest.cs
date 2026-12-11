using System;
using Content.Server._WG.Activity;
using NUnit.Framework;

namespace Content.Tests._WG.Activity;

/// <summary>Checks the activity level's smoothing, bursts and movement samples stay in 0..1 and keep their shape.</summary>
[TestFixture]
[TestOf(typeof(WGActivityMath))]
public sealed class WGActivityMathTest
{
    private const float Smoothing = 20f;

    [Test]
    public void OneTimeConstantCoversMostOfTheGap()
    {
        // From rest to a held sprint, one time constant reaches 1 - 1/e.
        var level = WGActivityMath.Smooth(0f, 1f, Smoothing, Smoothing);
        Assert.That(level, Is.EqualTo(1f - MathF.Exp(-1f)).Within(1e-5));
    }

    [Test]
    public void SecondStepsComposeIntoOneLongStep()
    {
        var level = 0.2f;
        for (var i = 0; i < 20; i++)
        {
            level = WGActivityMath.Smooth(level, 0.9f, 1f, Smoothing);
        }

        Assert.That(level, Is.EqualTo(WGActivityMath.Smooth(0.2f, 0.9f, 20f, Smoothing)).Within(1e-4));
    }

    [Test]
    public void SettlesOnAHeldSample()
    {
        var level = 1f;
        for (var i = 0; i < 600; i++)
        {
            level = WGActivityMath.Smooth(level, 0.1f, 1f, Smoothing);
        }

        Assert.That(level, Is.EqualTo(0.1f).Within(1e-4));
    }

    [Test]
    public void NoTimeKeepsTheLevelAndNoSmoothingJumps()
    {
        Assert.That(WGActivityMath.Smooth(0.3f, 1f, 0f, Smoothing), Is.EqualTo(0.3f));
        Assert.That(WGActivityMath.Smooth(0.3f, 1f, float.NaN, Smoothing), Is.EqualTo(0.3f));
        Assert.That(WGActivityMath.Smooth(0.3f, 1f, 1f, 0f), Is.EqualTo(1f));
        Assert.That(WGActivityMath.Smooth(0.3f, 1f, 1f, -5f), Is.EqualTo(1f));
    }

    [Test]
    public void PulsesAddAndClamp()
    {
        Assert.That(WGActivityMath.AddPulse(0.1f, 0.5f), Is.EqualTo(0.6f).Within(1e-6));
        Assert.That(WGActivityMath.AddPulse(0.8f, 0.5f), Is.EqualTo(1f));
        Assert.That(WGActivityMath.AddPulse(0.4f, -0.3f), Is.EqualTo(0.4f));
        Assert.That(WGActivityMath.AddPulse(0.4f, float.NaN), Is.EqualTo(0.4f));
    }

    [TestCase(false, false, false, 0.1f)]
    [TestCase(false, true, true, 0.1f)]
    [TestCase(true, false, false, 0.4f)]
    [TestCase(true, true, false, 1f)]
    [TestCase(true, true, true, 0.5f)]
    [TestCase(true, false, true, 0.2f)]
    public void MovementSamples(bool moving, bool sprinting, bool weightless, float expected)
    {
        var sample = WGActivityMath.Movement(moving, sprinting, weightless, 0.1f, 0.4f, 1f, 0.5f);
        Assert.That(sample, Is.EqualTo(expected).Within(1e-6));
    }

    [Test]
    public void WeightlessNeverFallsBelowStandingStill()
    {
        Assert.That(WGActivityMath.Movement(true, false, true, 0.1f, 0.4f, 1f, 0f), Is.EqualTo(0.1f).Within(1e-6));
    }

    [Test]
    public void ResultIsAlwaysInRange()
    {
        float[] values = { -1e30f, -1f, 0f, 0.5f, 1f, 2f, 1e30f, float.NegativeInfinity, float.PositiveInfinity,
            float.NaN };
        foreach (var a in values)
        {
            foreach (var b in values)
            {
                foreach (var c in values)
                {
                    var level = WGActivityMath.Smooth(a, b, c, Smoothing);
                    Assert.That(level, Is.InRange(0f, 1f), $"smooth {a}, {b}, {c} gave {level}");

                    level = WGActivityMath.Smooth(a, b, 1f, c);
                    Assert.That(level, Is.InRange(0f, 1f), $"smooth {a}, {b} over {c} gave {level}");
                }

                var pulsed = WGActivityMath.AddPulse(a, b);
                Assert.That(pulsed, Is.InRange(0f, 1f), $"pulse {a}, {b} gave {pulsed}");

                var moved = WGActivityMath.Movement(true, true, true, a, a, b, b);
                Assert.That(moved, Is.InRange(0f, 1f), $"movement {a}, {b} gave {moved}");
            }
        }
    }
}
