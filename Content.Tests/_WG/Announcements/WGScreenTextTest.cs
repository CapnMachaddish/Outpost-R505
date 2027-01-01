using System.Linq;
using System.Numerics;
using Content.Client._WG.Announcements;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Announcements;

/// <summary>Announcement text drawn over the game view wraps to it and stays inside it, centred.</summary>
[TestFixture]
[TestOf(typeof(WGScreenText))]
public sealed class WGScreenTextTest
{
    // Ten pixels a character, spaces included, as a font's advances count them.
    private static float Measure(string line) => line.Length * 10f;

    [Test]
    public void LongMessageFitsTheViewCentred()
    {
        var view = UIBox2.FromDimensions(new Vector2(40f, 0f), new Vector2(1000f, 700f));
        var message = string.Join(' ', Enumerable.Repeat("alpha bravo", 17));
        Assert.That(message, Has.Length.GreaterThan(200));

        var lines = WGScreenText.Wrap(message, view.Width * WGScreenText.MaxWidthShare, Measure);

        Assert.That(lines, Has.Count.GreaterThan(1));
        Assert.That(string.Join(' ', lines), Is.EqualTo(message), "only the spaces at the breaks go");
        Assert.Multiple(() =>
        {
            foreach (var line in lines)
            {
                var width = Measure(line);
                var left = WGScreenText.Left(view, width);
                Assert.That(width, Is.LessThanOrEqualTo(view.Width * WGScreenText.MaxWidthShare), line);
                Assert.That(left - view.Left, Is.EqualTo(view.Right - (left + width)).Within(0.01f), line);
            }
        });
    }

    [Test]
    public void AWordWiderThanTheViewIsBroken()
    {
        var lines = WGScreenText.Wrap(new string('a', 25), 100f, Measure);

        Assert.That(lines, Is.EqualTo(new[] { new string('a', 10), new string('a', 10), new string('a', 5) }));
    }

    [TestCase(1000f, 100f, TestName = "NarrowerViewKeepsWhatIsTyped")]
    [TestCase(100f, 1000f, TestName = "WiderViewKeepsWhatIsTyped")]
    public void WrappingAnewKeepsWhatIsTyped(float from, float to)
    {
        const string message = "hello world, hold for docking";
        var before = string.Concat(WGScreenText.Wrap(message, from, Measure));
        var after = string.Concat(WGScreenText.Wrap(message, to, Measure));
        Assert.That(before, Has.Length.Not.EqualTo(after.Length), "the two wrap differently");

        Assert.Multiple(() =>
        {
            for (var typed = 0; typed <= before.Length; typed++)
            {
                var now = WGScreenText.Typed(typed, before, after);
                Assert.That(after[..now].Replace(" ", ""), Is.EqualTo(before[..typed].Replace(" ", "")),
                    $"the same letters show after {typed} were typed");
            }

            Assert.That(WGScreenText.Typed(before.Length, before, after), Is.EqualTo(after.Length), "all typed stays all typed");
        });
    }
}
