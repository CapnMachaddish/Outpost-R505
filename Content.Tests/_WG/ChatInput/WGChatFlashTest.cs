using System;
using Content.Shared._WG.ChatInput;
using NUnit.Framework;

namespace Content.Tests._WG.ChatInput;

/// <summary>The flash at a refused message starts strong, stays within its swing and is over on time.</summary>
[TestFixture]
[TestOf(typeof(WGChatFlash))]
public sealed class WGChatFlashTest
{
    [Test]
    public void FadesFromFullToNothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFlash.Strength(0), Is.EqualTo(1));
            Assert.That(WGChatFlash.Strength(WGChatFlash.Duration / 2), Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(WGChatFlash.Strength(WGChatFlash.Duration), Is.Zero);
            Assert.That(WGChatFlash.Strength(WGChatFlash.Duration * 3), Is.Zero);
            Assert.That(WGChatFlash.Strength(-1), Is.Zero, "No flash is running before it starts.");
        });
    }

    [Test]
    public void ShakesBothWaysWithinItsSwingAndSettles()
    {
        var left = false;
        var right = false;
        for (var elapsed = 0f; elapsed < WGChatFlash.Duration; elapsed += 0.005f)
        {
            var offset = WGChatFlash.Offset(elapsed);
            Assert.That(MathF.Abs(offset), Is.LessThanOrEqualTo(WGChatFlash.Amplitude), $"The box moved too far at {elapsed}.");
            left |= offset < -0.5f;
            right |= offset > 0.5f;
        }

        Assert.Multiple(() =>
        {
            Assert.That(left && right, Is.True, "The box should move to both sides.");
            Assert.That(WGChatFlash.Offset(0), Is.Zero);
            Assert.That(WGChatFlash.Offset(WGChatFlash.Duration), Is.Zero, "The box should end where it began.");
        });
    }
}
