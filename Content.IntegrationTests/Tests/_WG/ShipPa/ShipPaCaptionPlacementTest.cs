#nullable enable
using System.Linq;
using Content.Client._WG.ShipPa;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.ShipPa;
using Content.Server.Power.Components;
using Content.Shared._WG.ShipPa;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.ShipPa;

/// <summary>The PA caption sits in the middle of the game view, which isn't the window's middle with chat beside it.</summary>
[TestFixture]
[TestOf(typeof(ShipPaMeshSystem))]
public sealed class ShipPaCaptionPlacementTest : InteractionTest
{
    [Test]
    public async Task CaptionIsCentredOnTheGameView()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var layout = config.GetCVar(CCVars.UILayout);

        // Announcing takes a working speaker on the ship.
        await Server.WaitPost(() =>
        {
            var speaker = SEntMan.SpawnAttachedTo("WGWallmountShipPaSpeaker", MapData.GridCoords);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(speaker).NeedsPower = false;
        });
        await WaitFor(Server, () => SEntMan.System<ShipPaSystem>().CountSpeakers(MapData.Grid.Owner).Online > 0);
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.System<ShipPaSystem>().CountSpeakers(MapData.Grid.Owner).Online, Is.GreaterThan(0), "the speaker works"));

        try
        {
            await Client.WaitPost(() => config.SetCVar(CCVars.UILayout, "Separated"));

            // Announced by the server, as in play: a broadcast added to the client's copy of the grid never showed.
            await Server.WaitAssertion(() => Assert.That(
                SEntMan.System<ShipPaSystem>().Announce(MapData.Grid.Owner, "Hold for docking."), Is.True, "the ship announces"));
            await WaitFor(Client, () => Caption() is { Visible: true, Width: > 0f } caption && View() is { } game
                && game.Width < UiMan.PopupRoot.Width && MathF.Abs(Middle(caption) - Middle(game)) <= 2f);

            await Client.WaitAssertion(() =>
            {
                var grid = CEntMan.GetComponent<TransformComponent>(CPlayer).GridUid;
                Assert.That(CEntMan.HasComponent<ShipPaBroadcastComponent>(grid), Is.True,
                    "the announcement reached the listener's ship");

                var panel = Caption();
                Assert.That(panel, Is.Not.Null, "the caption was drawn");
                Assert.That(panel!.Visible, Is.True, "the caption shows");

                var view = View()!;
                Assert.That(view.Width, Is.LessThan(UiMan.PopupRoot.Width), "chat has a pane of its own");
                Assert.That(Middle(panel), Is.EqualTo(Middle(view)).Within(2f), "the caption is in the middle of the game view");
            });
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(CCVars.UILayout, layout));
        }
    }

    private PanelContainer? Caption() =>
        UiMan.PopupRoot.Children.OfType<PanelContainer>().SingleOrDefault(c => c.Name == "ShipPaSubtitle");

    private MainViewport? View() => (UiMan.ActiveScreen as InGameScreen)?.GetWidget<MainViewport>();

    private static float Middle(Control control) => control.GlobalPosition.X + control.Width / 2f;

    /// <summary>Runs both sides until one of them has what the test needs; what follows says what is missing if it never has.</summary>
    private async Task WaitFor(RobustIntegrationTest.IntegrationInstance side, Func<bool> condition)
    {
        var met = false;
        for (var tick = 0; tick < 300 && !met; tick++)
        {
            await RunTicks(1);
            await side.WaitPost(() => met = condition());
        }
    }
}
