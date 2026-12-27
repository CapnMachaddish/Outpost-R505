using Content.Client._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>The title screen's glow swells between its limits and eases without overshooting.</summary>
[TestFixture]
[TestOf(typeof(WGGlow))]
public sealed class WGGlowTest
{
    /// <summary>A breath is dimmest at its start, brightest halfway and back where it began after a period.</summary>
    [Test]
    public void BreathStaysInRange()
    {
        Assert.That(WGGlow.Breath(0f, 4f, 0.4f), Is.EqualTo(0.4f).Within(1e-4f));
        Assert.That(WGGlow.Breath(2f, 4f, 0.4f), Is.EqualTo(1f).Within(1e-4f));
        Assert.That(WGGlow.Breath(4f, 4f, 0.4f), Is.EqualTo(0.4f).Within(1e-4f));
        for (var t = 0f; t < 4f; t += 0.1f)
            Assert.That(WGGlow.Breath(t, 4f, 0.4f), Is.InRange(0.3999f, 1.0001f));
    }

    /// <summary>Easing moves at its speed and stops on the target, up or down, however long the frame.</summary>
    [Test]
    public void ApproachStopsOnTheTarget()
    {
        Assert.That(WGGlow.Approach(0f, 1f, 2f, 0.25f), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(WGGlow.Approach(0f, 1f, 2f, 10f), Is.EqualTo(1f));
        Assert.That(WGGlow.Approach(1f, 0f, 2f, 0.25f), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(WGGlow.Approach(1f, 0f, 2f, 10f), Is.Zero);
    }
}
