#nullable enable
using System.Linq;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.Emotes;
using Content.Shared.Actions;
using Content.Shared.Speech;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Emotes;

/// <summary>Scream goes on the action bar as its player spawns, only for a player who asked for it.</summary>
[TestFixture]
public sealed class ScreamOnBarTest
{
    [Test]
    public async Task ScreamIsOnTheBarWhenAskedFor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var states = client.ResolveDependency<IStateManager>();
        await PoolManager.WaitUntil(client, () => states.CurrentState is GameplayState, 600);

        Assert.That(WGEmoteCVars.ScreamOnBar.DefaultValue, Is.False, "it has to be asked for");
        await client.WaitAssertion(() =>
        {
            client.CfgMan.SetCVar(WGEmoteCVars.ScreamOnBar, false);
            var tab = new WGInterfaceTab();
            Assert.That(tab.FindControl<CheckBox>("ScreamOnBarCheckBox").Pressed, Is.False);
        });

        await Spawn();
        Assert.That(await Screams(), Is.Zero, "Scream is on the bar of a player who didn't ask.");

        await client.WaitPost(() => client.CfgMan.SetCVar(WGEmoteCVars.ScreamOnBar, true));
        await pair.RunTicksSync(10);
        Assert.That(await Screams(), Is.Zero, "Turning the setting on changed a bar already in use.");

        await Spawn();
        Assert.That(await Screams(), Is.EqualTo(1), "Scream isn't on the bar of a player who asked.");

        await client.WaitPost(() => client.CfgMan.SetCVar(WGEmoteCVars.ScreamOnBar, false));
        await pair.CleanReturnAsync();
        return;

        async Task Spawn()
        {
            await server.WaitPost(() =>
            {
                var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            });
            await pair.RunTicksSync(20);
        }

        async Task<int> Screams()
        {
            var count = 0;
            await client.WaitAssertion(() =>
            {
                var actions = client.EntMan.System<SharedActionsSystem>();
                Assert.That(actions.GetActions(client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity!.Value).Count(action => IsScream(action.Comp)), Is.EqualTo(1),
                    "the body has no scream action to show");
                var bar = client.ResolveDependency<IUserInterfaceManager>().ActiveScreen!.GetWidget<ActionsBar>()!;
                count = bar.ActionsContainer.GetButtons()
                    .Count(button => actions.TryGetActionData(button.ActionId, out var action, false) && IsScream(action));
            });
            return count;
        }

        static bool IsScream(BaseActionComponent action) => action is InstantActionComponent { Event: ScreamActionEvent };
    }
}
