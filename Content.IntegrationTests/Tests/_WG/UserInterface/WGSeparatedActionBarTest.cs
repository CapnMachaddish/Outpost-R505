#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>On the separated chat screen a long action bar wraps before the alerts column, which draws over it.</summary>
[TestFixture]
[TestOf(typeof(SeparatedChatGameScreen))]
public sealed class WGSeparatedActionBarTest
{
    /// <summary>More than one row holds, so the bar runs to its limit.</summary>
    private const int Wakes = 40;

    [Test]
    public async Task ActionBarStopsShortOfTheAlerts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var states = client.ResolveDependency<IStateManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        await PoolManager.WaitUntil(client, () => states.CurrentState is GameplayState, 600);

        var layout = client.CfgMan.GetCVar(CCVars.UILayout);
        await client.WaitPost(() => client.CfgMan.SetCVar(CCVars.UILayout, nameof(ScreenType.Separated)));
        await server.WaitPost(() =>
        {
            var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var actions = server.System<SharedActionsSystem>();
            for (var i = 0; i < Wakes; i++)
            {
                actions.AddAction(body, "ActionWake");
            }

            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });
        await AssertClear("the body's own alerts", 1);

        // A column that has wrapped its alerts is wider.
        await client.WaitPost(() => ui.ActiveScreen!.GetWidget<AlertsUI>()!.MinWidth = 300);
        await AssertClear("a wide alerts column", 300);

        await client.WaitPost(() => client.CfgMan.SetCVar(CCVars.UILayout, layout));
        await pair.CleanReturnAsync();
        return;

        // Waits for the actions to arrive and the layout to settle, then checks what it settled on.
        async Task AssertClear(string state, float alertsWidth)
        {
            var settled = false;
            for (var tick = 0; tick < 300 && !settled; tick++)
            {
                await pair.RunTicksSync(1);
                await client.WaitPost(() => settled = ui.ActiveScreen is SeparatedChatGameScreen screen
                    && Buttons(screen).Count >= Wakes
                    && screen.GetWidget<AlertsUI>()!.AlertContainer.ChildCount > 0
                    && screen.GetWidget<AlertsUI>()!.Width >= alertsWidth
                    && Covered(screen) == 0);
            }

            await client.WaitAssertion(() =>
            {
                var screen = ui.ActiveScreen as SeparatedChatGameScreen;
                Assert.That(screen, Is.Not.Null, "the separated chat screen isn't up");
                var buttons = Buttons(screen!);
                var alerts = screen!.GetWidget<AlertsUI>()!;

                Assert.That(alerts.AlertContainer.ChildCount, Is.GreaterThan(0), "no alert ever showed");
                Assert.That(alerts.Width, Is.GreaterThanOrEqualTo(alertsWidth), "the alerts column never got its width");
                Assert.That(buttons, Has.Count.GreaterThanOrEqualTo(Wakes), "the bar doesn't hold the actions");
                Assert.That(buttons.Select(button => button.GlobalPosition.Y).Distinct().Count(), Is.GreaterThan(1),
                    "the bar never reached its limit");
                Assert.That(Covered(screen), Is.Zero, $"Action buttons are under the alerts column with {state}.");
            });
        }
    }

    private static List<ActionButton> Buttons(SeparatedChatGameScreen screen)
    {
        return screen.GetWidget<ActionsBar>()!.ActionsContainer.GetButtons().ToList();
    }

    /// <summary>How many action buttons lie under the alerts column.</summary>
    private static int Covered(SeparatedChatGameScreen screen)
    {
        var alerts = screen.GetWidget<AlertsUI>()!;
        return Buttons(screen).Count(button =>
            button.GlobalPosition.X < alerts.GlobalPosition.X + alerts.Width &&
            button.GlobalPosition.X + button.Width > alerts.GlobalPosition.X &&
            button.GlobalPosition.Y < alerts.GlobalPosition.Y + alerts.Height &&
            button.GlobalPosition.Y + button.Height > alerts.GlobalPosition.Y);
    }
}
