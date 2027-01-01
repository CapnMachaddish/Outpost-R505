#nullable enable
using Content.Client.Lathe.UI;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._WG.Lathe;

/// <summary>The lathe window's checkboxes are clicked where they are drawn.</summary>
[TestFixture]
[TestOf(typeof(LatheMenu))]
public sealed class LatheMenuTest
{
    /// <summary>Report 3168: each checkbox stretched over half the row, so a click well away from it ticked it.</summary>
    [Test]
    public async Task CheckboxesTakeOnlyTheirOwnWidthTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        LatheMenu menu = default!;
        var names = new[] { "LoopCheckbox", "SkipCheckbox" };

        await client.WaitPost(() =>
        {
            menu = new LatheMenu();
            menu.OpenCentered();
        });

        var laidOut = false;
        for (var tick = 0; tick < 120 && !laidOut; tick++)
        {
            await pair.RunTicksSync(1);
            await client.WaitPost(() => laidOut = Array.TrueForAll(names, name => menu.FindControl<CheckBox>(name).Size.X > 0f));
        }

        await client.WaitAssertion(() =>
        {
            foreach (var name in names)
            {
                var box = menu.FindControl<CheckBox>(name);
                Assert.That(box.Size.X, Is.GreaterThan(0f), $"{name} was never laid out");
                Assert.That(box.Size.X, Is.LessThanOrEqualTo(box.DesiredSize.X + 0.5f), $"{name} takes only its own width");
            }

            menu.Close();
        });

        await pair.CleanReturnAsync();
    }
}
