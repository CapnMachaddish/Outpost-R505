#nullable enable
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Viewport;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.DisplayOptions;

/// <summary>The world view gets taller with the width setting, and fills bars above and below it on wide monitors.</summary>
[TestFixture]
[TestOf(typeof(ViewportUIController))]
public sealed class ViewHeightTest : InteractionTest
{
    private static readonly CVarDef<bool>[] Switches =
        { CCVars.ViewportStretch, CCVars.ViewportVerticalFit, CCVars.ViewportScaleRender };

    private static readonly CVarDef<int>[] Numbers =
    {
        CCVars.ViewportWidth, CCVars.ViewportFixedScaleFactor, CCVars.ViewportSnapToleranceMargin,
        CCVars.ViewportSnapToleranceClip,
    };

    [Test]
    public async Task HeightFollowsTheWidth()
    {
        await WithView((cfg, view) =>
        {
            foreach (var stretch in new[] { true, false })
            {
                cfg.SetCVar(CCVars.ViewportVerticalFit, false);
                cfg.SetCVar(CCVars.ViewportStretch, stretch);

                foreach (var (width, height) in new[] { (15, 15), (21, 15), (27, 15), (29, 16), (30, 17) })
                {
                    cfg.SetCVar(CCVars.ViewportWidth, width);
                    Assert.That(Tiles(view), Is.EqualTo(new Vector2(width, height)), $"width {width}, stretch {stretch}");
                }
            }
        });
    }

    [Test]
    public async Task TurningStretchOffUsesTheWidthSetting()
    {
        await WithView((cfg, view) =>
        {
            cfg.SetCVar(CCVars.ViewportWidth, 21);
            cfg.SetCVar(CCVars.ViewportVerticalFit, true);
            cfg.SetCVar(CCVars.ViewportStretch, true);
            Assert.That(Tiles(view).X, Is.EqualTo(30), "a vertically fitted view ignores the width setting");

            cfg.SetCVar(CCVars.ViewportStretch, false);
            Assert.That(Tiles(view), Is.EqualTo(new Vector2(21, 15)));
        });
    }

    /// <summary>The scale stays what it was, so a monitor that had no bars above and below sees what it saw before.</summary>
    [TestCase(1920, 1080, 2, 540)]
    [TestCase(2560, 1080, 2, 540)]
    [TestCase(3840, 2160, 4, 540)]
    [TestCase(2560, 1440, 3, 480)]
    [TestCase(3440, 1440, 3, 480)]
    [TestCase(1920, 1200, null, 480)]
    public async Task AVerticallyFittedViewFillsTheBars(int x, int y, int? scale, int height)
    {
        await WithView((cfg, view) =>
        {
            cfg.SetCVar(CCVars.ViewportVerticalFit, true);
            cfg.SetCVar(CCVars.ViewportStretch, true);

            // Twice: the second pass must not pick its scale from the grown view.
            for (var i = 0; i < 2; i++)
            {
                view.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(x, y) / view.UIScale));
                view.UpdateCfg();
                Assert.That(view.PixelSize, Is.EqualTo(new Vector2i(x, y)));
                Assert.That(view.Viewport.ViewportSize, Is.EqualTo(new Vector2i(960, height)));
                Assert.That(view.Viewport.FixedStretchSize, Is.EqualTo(scale is { } by ? new Vector2i(960, height) * by : (Vector2i?) null));
            }
        });
    }

    private static Vector2 Tiles(MainViewport view)
    {
        return (Vector2) view.Viewport.ViewportSize / EyeManager.PixelsPerMeter;
    }

    /// <summary>Runs a check on the game screen's view with every viewport setting set, then puts the settings back.</summary>
    private async Task WithView(Action<IConfigurationManager, MainViewport> check)
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var serverCfg = Server.ResolveDependency<IConfigurationManager>();
        var (min, max) = (serverCfg.GetCVar(CCVars.ViewportMinimumWidth), serverCfg.GetCVar(CCVars.ViewportMaximumWidth));
        var switches = Array.ConvertAll(Switches, cvar => cfg.GetCVar(cvar));
        var numbers = Array.ConvertAll(Numbers, cvar => cfg.GetCVar(cvar));

        await Server.WaitPost(() =>
        {
            serverCfg.SetCVar(CCVars.ViewportMinimumWidth, 15);
            serverCfg.SetCVar(CCVars.ViewportMaximumWidth, 30);
        });
        await RunTicks(10);

        try
        {
            await Client.WaitAssertion(() =>
            {
                cfg.SetCVar(CCVars.ViewportScaleRender, true);
                cfg.SetCVar(CCVars.ViewportFixedScaleFactor, 2);
                cfg.SetCVar(CCVars.ViewportSnapToleranceMargin, 64);
                cfg.SetCVar(CCVars.ViewportSnapToleranceClip, 32);
                check(cfg, ui.ActiveScreen!.GetWidget<MainViewport>()!);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                for (var i = 0; i < Switches.Length; i++)
                {
                    cfg.SetCVar(Switches[i], switches[i]);
                }

                for (var i = 0; i < Numbers.Length; i++)
                {
                    cfg.SetCVar(Numbers[i], numbers[i]);
                }
            });
            await Server.WaitPost(() =>
            {
                serverCfg.SetCVar(CCVars.ViewportMinimumWidth, min);
                serverCfg.SetCVar(CCVars.ViewportMaximumWidth, max);
            });
            await RunTicks(10);
        }
    }
}
