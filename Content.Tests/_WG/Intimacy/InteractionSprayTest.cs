using System.Numerics;
using Content.Client._WG.Intimacy;
using NUnit.Framework;

namespace Content.Tests._WG.Intimacy;

/// <summary>Liquid flight stays ballistic in screen space as the camera turns.</summary>
[TestFixture]
public sealed class InteractionSprayTest
{
    [TestCase(0f, 1f)]
    [TestCase(1f, 0f)]
    public void DropsAccelerateDownAndLandOnTarget(float x, float y)
    {
        var up = new Vector2(x, y);
        var right = new Vector2(y, -x);
        var start = new Vector2(3, -2);
        var end = start + right * 0.35f - up * 0.4f;
        const float duration = 0.5f;
        Vector2 At(float t) => InteractionOverlay.FlightPoint(start, end, up, t, duration);

        Assert.That(At(0), Is.EqualTo(start));
        Assert.That(Vector2.Distance(At(duration), end), Is.LessThan(0.00001f));
        Assert.That(Vector2.Dot(At(0.1f) - start, up), Is.Positive);
        for (var i = 1; i < 5; i++)
        {
            var acceleration = (At((i + 1) * 0.1f) - 2 * At(i * 0.1f) + At((i - 1) * 0.1f)) / 0.01f;
            Assert.That(Vector2.Dot(acceleration, up), Is.EqualTo(-9.81f).Within(0.001f));
            Assert.That(Vector2.Dot(acceleration, right), Is.Zero.Within(0.001f));
        }
    }
}
