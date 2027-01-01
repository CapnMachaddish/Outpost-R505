using Content.Client._WG.ChatFade;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFade;

/// <summary>The chat window's fade: when it starts, how far it goes, and that a faded line can be brought back.</summary>
[TestFixture]
[TestOf(typeof(WGChatFade))]
public sealed class WGChatFadeTest
{
    [Test]
    public void NothingFadesUntilTheCursorHasBeenAwayAWhile()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFade.Step(0, true, WGChatFade.Delay / 2, 0.1f), Is.Zero);
            Assert.That(WGChatFade.Step(0, true, WGChatFade.Delay, 0.1f), Is.GreaterThan(0));
            Assert.That(WGChatFade.Step(0, false, 0, 0.1f), Is.Zero);
        });
    }

    [Test]
    public void ItFadesOutSlowlyAndComesBackFast()
    {
        var progress = 0f;
        var frames = 0;
        while (progress < 1 && frames++ < 1000)
        {
            progress = WGChatFade.Step(progress, true, WGChatFade.Delay + 1, 1 / 60f);
        }

        var back = 0;
        while (progress > 0 && back++ < 1000)
        {
            progress = WGChatFade.Step(progress, false, 0, 1 / 60f);
        }

        Assert.Multiple(() =>
        {
            Assert.That(frames / 60f, Is.EqualTo(WGChatFade.OutTime).Within(0.05f));
            Assert.That(back / 60f, Is.EqualTo(WGChatFade.InTime).Within(0.05f));
            Assert.That(back, Is.LessThan(frames));
        });
    }

    [Test]
    public void TheBackgroundFadesFromThePlayersOpacityToNothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFade.Background(0.8f, 0), Is.EqualTo(0.8f));
            Assert.That(WGChatFade.Background(0.8f, 0.5f), Is.EqualTo(0.4f).Within(0.0001f));
            Assert.That(WGChatFade.Background(0.8f, 1), Is.Zero);
            Assert.That(WGChatFade.Window(0), Is.EqualTo(1f));
            Assert.That(WGChatFade.Window(1), Is.EqualTo(WGChatFade.FadedWindow).Within(0.0001f));
        });
    }

    [Test]
    public void TheFadeEasesInAndOut()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFade.Ease(0), Is.Zero);
            Assert.That(WGChatFade.Ease(1), Is.EqualTo(1f));
            Assert.That(WGChatFade.Ease(0.5f), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(WGChatFade.Ease(0.1f), Is.LessThan(0.1f), "It should start gently.");
            Assert.That(WGChatFade.Ease(0.9f), Is.GreaterThan(0.9f), "It should settle gently.");
            Assert.That(WGChatFade.Ease(2), Is.EqualTo(1f));
        });
    }

    [Test]
    public void ComingBackAnswersAtOnceAndTurningDoesNotJump()
    {
        Assert.Multiple(() =>
        {
            // A whole fade out and back reaches both ends.
            Assert.That(WGChatFade.Shown(1, true, 0, 0), Is.EqualTo(1f));
            Assert.That(WGChatFade.Shown(0, false, 1, 1), Is.Zero);

            // A quarter of the way back, more than a quarter of the window is already back.
            Assert.That(WGChatFade.Shown(0.75f, false, 1, 1), Is.LessThan(0.75f));

            // Turning either way starts from what is on show.
            Assert.That(WGChatFade.Shown(0.6f, false, 0.6f, 0.4f), Is.EqualTo(0.4f).Within(0.0001f));
            Assert.That(WGChatFade.Shown(0.3f, true, 0.3f, 0.2f), Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(WGChatFade.Shown(1, true, 0.3f, 0.2f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(WGChatFade.Shown(0, false, 0.6f, 0.4f), Is.Zero);
        });
    }

    [Test]
    public void AsManyLinesFollowTheFadeAsCanBeOnShow()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFade.VisibleLines(300), Is.GreaterThanOrEqualTo(300 / (int) WGChatFade.ShortestLine));
            Assert.That(WGChatFade.VisibleLines(0), Is.EqualTo(1));
            Assert.That(WGChatFade.VisibleLines(100_000), Is.EqualTo(WGChatFade.Tail));
        });
    }

    [Test]
    public void AFadedLineKeepsItsWordsAndComesBack()
    {
        var line = new FormattedMessage();
        line.PushColor(Color.White);
        line.AddMarkupOrThrow("[bold]Bob[/bold] says, \"[color=#ff000080]hello[/color] there\"");
        line.Pop();

        var faded = WGChatFade.Scale(line, 0.25f);
        var further = WGChatFade.Scale(faded, 0.5f);
        var back = WGChatFade.Scale(further, 1);

        Assert.Multiple(() =>
        {
            Assert.That(faded.ToString(), Is.EqualTo(line.ToString()), "Fading changed the words.");
            Assert.That(faded.Count, Is.EqualTo(line.Count));
            Assert.That(WGChatFade.IsFaded(faded), Is.True);
            Assert.That(Alpha(faded, 0), Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(Alpha(faded, 1), Is.EqualTo(Alpha(line, 1) * 0.25f).Within(0.001f));

            // Each step is from the colour before the fade, not from the last step.
            Assert.That(Alpha(further, 0), Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(Alpha(further, 1), Is.EqualTo(Alpha(line, 1) * 0.5f).Within(0.001f));

            Assert.That(WGChatFade.IsFaded(back), Is.False);
            Assert.That(Alpha(back, 0), Is.EqualTo(1f));
            Assert.That(Alpha(back, 1), Is.EqualTo(Alpha(line, 1)));
        });
    }

    /// <summary>The alpha of the nth colour tag in a message.</summary>
    private static float Alpha(FormattedMessage message, int nth)
    {
        foreach (var node in message.Nodes)
        {
            if (node.Name != "color" || node.Closing || !node.Value.TryGetColor(out var color))
                continue;

            if (nth-- == 0)
                return color.Value.A;
        }

        Assert.Fail("The message has no such colour tag.");
        return 0;
    }
}
