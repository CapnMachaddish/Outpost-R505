#nullable enable annotations

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Changelog;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>Checks that the changelog's layout comes to rest instead of being done again every frame.</summary>
[TestFixture]
[TestOf(typeof(WGStableScrollContainer))]
public sealed class WGStableScrollContainerTest
{
    private const float FractionalScale = 0.9f;
    private const int FrameLimit = 30;

    [Test]
    public async Task ChangelogLayoutSettles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var oldScale = client.CfgMan.GetCVar(CVars.DisplayUIScale);
        DefaultWindow window = default!;
        ScrollContainer scroll = default!;
        MeasureProbe probe = default!;

        try
        {
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(CVars.DisplayUIScale, FractionalScale);
                probe = new MeasureProbe();
                var tab = new ChangelogTab();
                scroll = Descendants(tab).OfType<ScrollContainer>().Single();
                scroll.Children.OfType<BoxContainer>().Single().AddChild(probe);
                window = new DefaultWindow();
                window.Contents.AddChild(new TabContainer { Children = { tab } });
                window.OpenCentered();
            });

            // Which widths round differently depends on the window's borders, so a run of them is tried.
            for (var width = 500; width < 510; width++)
            {
                await client.WaitPost(() => window.SetSize = new Vector2(width, 400));
                await AssertSettles($"after opening at width {width}");
                await client.WaitAssertion(() =>
                {
                    Assert.That(window.Width, Is.EqualTo(width).Within(0.01f), "The window took its new width.");
                    var before = scroll.VScroll;
                    scroll.VScroll += 50;
                    Assert.That(scroll.VScroll, Is.GreaterThan(before), $"The changelog scrolled at width {width}.");
                });
                await AssertSettles($"after scrolling at width {width}");
            }
        }
        finally
        {
            await client.WaitPost(() =>
            {
                window?.Close();
                client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
            });
        }

        await pair.CleanReturnAsync();

        async Task AssertSettles(string when)
        {
            // The first frame picks up the change.
            await client.WaitRunTicks(1);
            for (var frame = 0; frame < FrameLimit; frame++)
            {
                var before = probe.Measured;
                await client.WaitRunTicks(1);
                if (probe.Measured == before)
                {
                    Assert.That(probe.MeasuredWidth, Is.EqualTo(probe.Width).Within(0.01f),
                        $"The contents were measured at the width they were placed at {when}.");
                    return;
                }
            }

            Assert.Fail($"The changelog's contents were still measured every frame {when}.");
        }
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    /// <summary>Takes the width it is offered, as wrapped text does, and counts how often it is measured.</summary>
    private sealed class MeasureProbe : Control
    {
        public int Measured { get; private set; }
        public float MeasuredWidth { get; private set; }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            Measured++;
            MeasuredWidth = availableSize.X;
            return new Vector2(MathF.Min(availableSize.X, 5000), 2000);
        }
    }
}
