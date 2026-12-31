#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.ActionOrder;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared._WG.ActionOrder;
using Content.Shared._WG.Emotes;
using Content.Shared.Inventory;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.ActionOrder;

/// <summary>The action bar keeps its player's layout in a new body and as an item is worn again.</summary>
[TestFixture]
[TestOf(typeof(WGActionLayout))]
public sealed class ActionOrderTest
{
    private const string Hat = "ClothingHeadHatHardhatBlue";
    private const string HatAction = "ActionToggleLight";
    private const string Slot = "head";
    private const string OffByDefault = "ActionScream";

    [Test]
    public async Task LayoutOutlivesBodyAndItem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var states = client.ResolveDependency<IStateManager>();
        await WaitFor(() => states.CurrentState is GameplayState, () => "the client never got into the game");

        await client.WaitPost(() =>
        {
            client.CfgMan.SetCVar(WGActionOrderCVars.Remember, true);
            client.CfgMan.SetCVar(WGActionOrderCVars.Layout, string.Empty);
            client.CfgMan.SetCVar(WGEmoteCVars.ScreamOnBar, false);
        });

        await Spawn();
        await WaitForBar(bar => bar.Contains(HatAction) && bar.Count >= 3);

        // A right click takes an action off the bar, and the layout is saved.
        var takenOff = string.Empty;
        ActionButton? button = null;
        await client.WaitPost(() =>
        {
            button = Buttons().First(b => Prototype(b) is { } id && id != HatAction);
            takenOff = Prototype(button)!;
        });
        await RightClick(pair, button!);
        await WaitForBar(bar => !bar.Contains(takenOff));

        // The same actions the other way round.
        var expected = new List<string>();
        await client.WaitAssertion(() =>
        {
            var layout = WGActionLayout.Parse(client.CfgMan.GetCVar(WGActionOrderCVars.Layout));
            Assert.That(layout.Removed, Has.Count.EqualTo(1), "the action taken off wasn't remembered");
            Assert.That(layout.Order, Has.Count.EqualTo(Bar().Count), "the layout isn't the bar");

            layout.Remember(layout.Order.Reverse().ToList(), new List<string>());
            client.CfgMan.SetCVar(WGActionOrderCVars.Layout, layout.Format());
            expected = Bar();
            expected.Reverse();
            Assert.That(expected[^1], Is.Not.EqualTo(HatAction), "the hat's action would end up last anyway");
        });

        await Spawn();
        await WaitForBar(bar => bar.SequenceEqual(expected));

        var inventory = server.System<InventorySystem>();
        EntityUid hat = default;
        await server.WaitPost(() =>
        {
            var body = pair.Player!.AttachedEntity!.Value;
            Assert.That(inventory.TryUnequip(body, Slot, out var removed, force: true), "the hat didn't come off");
            hat = removed!.Value;
        });
        await WaitForBar(bar => !bar.Contains(HatAction));

        await server.WaitPost(() =>
        {
            var body = pair.Player!.AttachedEntity!.Value;
            Assert.That(inventory.TryEquip(body, hat, Slot, force: true), "the hat didn't go back on");
        });
        await WaitForBar(bar => bar.SequenceEqual(expected));

        // An action that is off the bar by default stays on it once put there, and off it once taken off.
        await PutOnBar(OffByDefault);
        await Spawn();
        await WaitForBar(bar => bar.Contains(OffByDefault));

        await client.WaitPost(() => button = Buttons().First(b => Prototype(b) == OffByDefault));
        await RightClick(pair, button!);
        await WaitForBar(bar => !bar.Contains(OffByDefault));
        await client.WaitAssertion(() =>
        {
            var layout = WGActionLayout.Parse(client.CfgMan.GetCVar(WGActionOrderCVars.Layout));
            Assert.That(layout.Removed, Does.Contain(OffByDefault), "taking the action off wasn't remembered");
        });

        await Spawn();
        await WaitForBar(bar => bar.SequenceEqual(expected));

        await PutOnBar(OffByDefault);
        await Spawn();
        await WaitForBar(bar => bar.Contains(OffByDefault));

        await pair.CleanReturnAsync();
        return;

        // Saves the layout that dragging the action to the end of the bar would.
        async Task PutOnBar(string action)
        {
            await client.WaitPost(() =>
            {
                var layout = WGActionLayout.Parse(client.CfgMan.GetCVar(WGActionOrderCVars.Layout));
                layout.Remember(layout.Order.Append(action).ToList(), new List<string>());
                client.CfgMan.SetCVar(WGActionOrderCVars.Layout, layout.Format());
            });
        }

        async Task Spawn()
        {
            EntityUid body = default;
            await server.WaitPost(() =>
            {
                body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                var hat = server.EntMan.SpawnAttachedTo(Hat, map.GridCoords);
                Assert.That(server.System<InventorySystem>().TryEquip(body, hat, Slot, force: true), "the hat didn't go on");
                server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            });

            var netBody = server.EntMan.GetNetEntity(body);

            // The old body's bar shows until then.
            var players = client.ResolveDependency<IPlayerManager>();
            await WaitFor(
                () => client.EntMan.GetNetEntity(players.LocalEntity) == netBody,
                () => "the client never got its new body");
        }

        Task WaitForBar(System.Func<List<string>, bool> condition)
        {
            return WaitFor(
                () => condition(Bar()),
                () => $"The bar never got there: {string.Join(", ", Bar())}\n" +
                      $"layout: {client.CfgMan.GetCVar(WGActionOrderCVars.Layout)}");
        }

        async Task WaitFor(System.Func<bool> condition, System.Func<string> failure)
        {
            var met = false;
            for (var tick = 0; tick < 600 && !met; tick++)
            {
                await pair.RunTicksSync(1);
                await client.WaitPost(() => met = condition());
            }

            await client.WaitAssertion(() => Assert.That(met, failure()));
        }

        List<ActionButton> Buttons()
        {
            var bar = client.ResolveDependency<IUserInterfaceManager>().ActiveScreen?.GetWidget<ActionsBar>();
            return bar?.ActionsContainer.GetButtons().ToList() ?? new List<ActionButton>();
        }

        List<string> Bar() => Buttons().Select(Prototype).OfType<string>().ToList();

        string? Prototype(ActionButton shown)
        {
            return client.EntMan.TryGetComponent(shown.ActionId, out MetaDataComponent? meta)
                ? meta.EntityPrototype?.ID
                : null;
        }
    }

    private static async Task RightClick(TestPair pair, Control control)
    {
        var coords = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await pair.Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIRightClick, state, coords, default, default, default));
            await pair.RunTicksSync(1);
        }
    }
}
