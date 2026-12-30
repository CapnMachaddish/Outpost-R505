#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.SafetyDepositBox;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Shared._WG.SafetyDepositBox.BUI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>The console's pen edits a stored box's name in its row, and a list update doesn't take what was typed.</summary>
[TestFixture]
[TestOf(typeof(SafetyDepositConsoleWindow))]
public sealed class SafetyDepositRenameWindowTest
{
    private static readonly Vector2 Size = new(650, 550);

    [Test]
    public async Task PenRenamesAStoredBox()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var stored = new SafetyDepositBoxInfo(Guid.NewGuid(), "Tester", true, "Old", "SafetyDepositBoxSmall", null, null);
            var outside = new SafetyDepositBoxInfo(Guid.NewGuid(), "Tester", false, new string('W', 50), "SafetyDepositBoxSmall", DateTime.UtcNow, 1);
            var window = new SafetyDepositConsoleWindow();
            var renamed = new List<(Guid Box, string Name)>();
            window.OnRenamePressed += (box, name) => renamed.Add((box, name));
            window.OpenCentered();
            Show(window, State(stored, outside));

            var pens = Pens(window);
            Assert.That(pens, Has.Count.EqualTo(2), "Not every box has a rename button.");
            Assert.That(pens.Count(pen => pen.Disabled), Is.EqualTo(1), "Only the box that is out should refuse a rename.");

            foreach (var button in Descendants(window).OfType<Button>())
                Assert.That(button.GlobalPosition.X + button.Width, Is.LessThanOrEqualTo(window.GlobalPosition.X + Size.X), "A long name pushed a button out of the window.");

            WGButtonTestInput.Click(pens.Single(pen => !pen.Disabled));
            Assert.That(Edit(window)!.Text, Is.EqualTo("Old"), "The field doesn't start with the name the box has.");
            Edit(window)!.Text = "New";

            Show(window, State(stored, outside));
            Assert.That(Edit(window)?.Text, Is.EqualTo("New"), "A list update dropped what was typed.");
            Assert.That(Edit(window)!.Width, Is.GreaterThan(100), "The field has no room to type in.");
            Assert.That(Pens(window).Select(pen => pen.Width), Is.All.GreaterThan(0), "The field leaves the pen no room.");

            Edit(window)!.ForceSubmitText();
            Assert.That(renamed, Is.EqualTo(new[] { (stored.BoxId, "New") }));
            Assert.That(Edit(window), Is.Null, "The field stayed open after saving.");

            WGButtonTestInput.Click(Pens(window).Single(pen => !pen.Disabled));
            Edit(window)!.ReleaseKeyboardFocus();
            Assert.That(Edit(window), Is.Null, "Leaving the field didn't cancel.");
            Assert.That(renamed, Has.Count.EqualTo(1), "Leaving the field saved the name.");

            WGButtonTestInput.Click(Pens(window).Single(pen => !pen.Disabled));
            Show(window, State(stored with { IsDeposited = false }, outside));
            Assert.That(Edit(window), Is.Null, "A box that has gone out can still be renamed.");
            window.Close();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Gives the window a state and lays it out at its smallest size.</summary>
    private static void Show(SafetyDepositConsoleWindow window, SafetyDepositConsoleState state)
    {
        window.UpdateState(state);
        foreach (var control in Descendants(window).Prepend(window))
        {
            control.InvalidateMeasure();
            control.InvalidateArrange();
        }

        window.Measure(Size);
        window.Arrange(UIBox2.FromDimensions(Vector2.Zero, Size));
    }

    private static SafetyDepositConsoleState State(params SafetyDepositBoxInfo[] boxes)
    {
        return new SafetyDepositConsoleState(boxes.ToList(), 0, false, null, 1, 1, 1, 1);
    }

    private static List<Button> Pens(Control window)
    {
        var tips = new[] { Loc.GetString("safety-deposit-console-rename"), Loc.GetString("safety-deposit-console-rename-out") };
        return Descendants(window).OfType<Button>().Where(button => tips.Contains(button.ToolTip)).ToList();
    }

    private static LineEdit? Edit(Control window) => Descendants(window).OfType<LineEdit>().SingleOrDefault();

    private static IEnumerable<Control> Descendants(Control root)
    {
        return root.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}
