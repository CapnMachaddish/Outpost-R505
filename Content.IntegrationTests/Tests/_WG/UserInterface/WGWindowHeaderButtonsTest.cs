#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.WindowHeader;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>The title bar buttons of both window chromes sit inside the header strip, clear of its border lines.</summary>
[TestFixture]
[TestOf(typeof(WGWindowHeaderButtons))]
public sealed class WGWindowHeaderButtonsTest
{
    // Fixed numbers, not the constants the code applies: the strip's 2 px top and 3 px bottom lines plus a 2 px gap.
    private const float ButtonHeight = 15;
    private const float MinTop = 4;
    private const float MinBottom = 5;
    private const float Tolerance = 0.01f;

    [Test]
    public async Task HeaderButtonsFitTheStrip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        FancyWindow fancy = default!;
        DefaultWindow plain = default!;

        await client.WaitPost(() =>
        {
            fancy = new FancyWindow { Title = "Fancy", SetSize = new Vector2(400, 300) };
            fancy.Open(new Vector2(100, 100));
            plain = new DefaultWindow { Title = "Plain", SetSize = new Vector2(400, 300) };
            plain.Open(new Vector2(600, 100));
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            foreach (var window in new BaseWindow[] { fancy, plain })
            {
                var name = window.GetType().Name;
                var close = FindCloseButton(window);
                Assert.That(close?.Parent?.Parent, Is.Not.Null, $"{name}: no title bar close button");
                var header = close!.Parent!.Parent!;
                var buttons = close.Parent!.Children.OfType<TextureButton>().Where(b => b.Visible).ToList();
                Assert.That(buttons, Has.Count.GreaterThanOrEqualTo(1));

                foreach (var button in buttons)
                {
                    var top = button.GlobalPosition.Y - header.GlobalPosition.Y;
                    var bottom = header.Size.Y - (top + button.Size.Y);
                    Assert.Multiple(() =>
                    {
                        Assert.That(button.Size.Y, Is.EqualTo(ButtonHeight).Within(Tolerance),
                            $"{name}: header button height");
                        Assert.That(top, Is.GreaterThanOrEqualTo(MinTop - Tolerance),
                            $"{name}: a header button is too close to the strip's top line");
                        Assert.That(bottom, Is.GreaterThanOrEqualTo(MinBottom - Tolerance),
                            $"{name}: a header button is too close to the strip's bottom line");
                    });
                }
            }

            fancy.Close();
            plain.Close();
        });

        await pair.CleanReturnAsync();
    }

    private static TextureButton? FindCloseButton(Control root)
    {
        var queue = new Queue<Control>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var control))
        {
            if (control is TextureButton button && button.HasStyleClass(DefaultWindow.StyleClassWindowCloseButton))
                return button;

            foreach (var child in control.Children)
                queue.Enqueue(child);
        }

        return null;
    }
}
