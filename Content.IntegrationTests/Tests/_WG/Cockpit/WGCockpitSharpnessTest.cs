#nullable enable
using System.Numerics;
using Content.Client.Viewport;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cockpit;

/// <summary>The cockpit's world view stays sharp when it is narrower than the picture it shows.</summary>
[TestFixture]
[TestOf(typeof(ScalingViewport))]
public sealed class WGCockpitSharpnessTest
{
    [Test]
    public async Task CroppedViewRendersAtTheScaleItIsDrawnAt()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            var viewport = new ScalingViewport
            {
                ViewportSize = new Vector2i(960, 480),
                RenderScaleMode = ScalingViewportRenderScaleMode.CeilInt,
                IgnoreDimension = ScalingViewportIgnoreDimension.Horizontal,
            };
            ui.RootControl.AddChild(viewport);

            try
            {
                // The GUNS tab at 1920x1080: 1.44 times the picture's height, but not quite its width.
                viewport.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(948, 690) / viewport.UIScale));
                Assert.That(Scale(), Is.EqualTo(1), "The plain view changed, so the cockpit may not need its own setting.");

                viewport.WgSharpWhenCropped = true;
                Assert.That(Scale(), Is.EqualTo(2));
            }
            finally
            {
                viewport.Orphan();
            }

            int Scale()
            {
                viewport.GetLocalToScreenMatrix();
                return viewport.CurrentRenderScale;
            }
        });

        await pair.CleanReturnAsync();
    }
}