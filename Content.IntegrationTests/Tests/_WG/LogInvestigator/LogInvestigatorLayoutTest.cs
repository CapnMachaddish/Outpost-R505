#nullable enable annotations

using System.Numerics;
using Content.Client._WG.LogInvestigator;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.LogInvestigator;

/// <summary>Checks that the investigator's detail pane keeps its width and a wider window goes to the logs.</summary>
public sealed class LogInvestigatorLayoutTest
{
    private const float Bar = 8;

    [Test]
    public async Task WiderWindowWidensTheLogs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            using var window = new LogInvestigatorWindow();
            var split = Find<SidePaneSplit>(window);
            Assert.That(split, Is.Not.Null, "The window holds the pane split.");
            var logs = split!.GetChild(0);

            Layout(split, 1300);
            Assert.That(logs.Width, Is.EqualTo(1300 - 400 - Bar).Within(0.5f), "The detail pane starts at 400.");

            Layout(split, 1800);
            Assert.That(logs.Width, Is.EqualTo(1800 - 400 - Bar).Within(0.5f), "A wider window widens the logs alone.");

            split.SideWidth = 100;
            Layout(split, 1800);
            Assert.That(logs.Width, Is.EqualTo(1800 - split.SideMinWidth - Bar).Within(0.5f), "The detail pane stops at its minimum.");

            split.SideWidth = 5000;
            Layout(split, 1800);
            Assert.That(logs.Width, Is.EqualTo(split.LeftMinWidth).Within(0.5f), "The logs stop at their minimum.");
        });
        await pair.CleanReturnAsync();
    }

    private static void Layout(Control control, float width)
    {
        var size = new Vector2(width, 800);
        control.InvalidateMeasure();
        control.Measure(size);
        control.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
    }

    private static T? Find<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T found)
                return found;
            if (Find<T>(child) is { } deeper)
                return deeper;
        }

        return null;
    }
}
