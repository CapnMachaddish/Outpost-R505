#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.GameHub;
using Content.Client._WG.JoinQueue;
using Content.Client._WG.PowderToy;
using Content.Shared._WG.GameHub;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.UnitTesting;
using ServerQueue = Content.Server._WG.JoinQueue.JoinQueueManager;

namespace Content.IntegrationTests.Tests._WG.JoinQueue;

/// <summary>A player waiting in the join queue has a button for every game and can fetch the data Freedoom needs.</summary>
[TestFixture]
[TestOf(typeof(JoinQueueScreen))]
public sealed class JoinQueueArcadeTest
{
    [Test]
    public async Task QueuedPlayerReachesTheGameData()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var states = client.ResolveDependency<IStateManager>();
        var data = client.ResolveDependency<WGGameDataManager>();

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        var bypass = cfg.GetCVar(CCVars.AdminBypassMaxPlayers);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 0);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, false);
        });

        var screen = states.CurrentState.GetType();
        client.SetConnectTarget(server);
        await client.WaitPost(() => client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() => Assert.That(server.ResolveDependency<ServerQueue>().WaitingCount, Is.EqualTo(1)));
        await client.WaitAssertion(() => Assert.That(states.CurrentState, Is.TypeOf<JoinQueueState>()));

        var ui = client.ResolveDependency<IUserInterfaceManager>();
        Button toy = default!;
        await client.WaitAssertion(() =>
        {
            var buttons = Below(ui.StateRoot).OfType<Button>().ToList();
            var shown = buttons.Select(button => button.Text).ToList();
            foreach (var game in client.ProtoMan.EnumeratePrototypes<WGGamePrototype>())
            {
                Assert.That(shown, Does.Contain(Loc.GetString("join-queue-arcade-play", ("game", Loc.GetString(game.Name)))),
                    $"The queue doesn't offer {game.ID}.");
            }

            var name = Loc.GetString("join-queue-arcade-play", ("game", Loc.GetString(client.ProtoMan.Index<WGGamePrototype>(WGGameHubSystem.PowderToyGame).Name)));
            toy = buttons.Single(button => button.Text == name);
            Assert.That(ui.WindowRoot.Children.OfType<PowderToyWindow>(), Is.Empty);
        });

        await Click(client, toy);
        await client.WaitAssertion(() =>
        {
            var window = ui.WindowRoot.Children.OfType<PowderToyWindow>().SingleOrDefault();
            Assert.That(window, Is.Not.Null, "The Powder Toy doesn't open in the queue.");
            window!.Close();
        });

        await client.WaitPost(() => client.System<WGGameHubSystem>().RequestManifest(WGGameHubSystem.DoomGame));
        // The server hashes the whole data file on a worker thread, which takes wall-clock time that ticks don't measure;
        // a busy CI runner can need several seconds.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (data.GetStatus(WGGameHubSystem.DoomGame) == WGGameDataStatus.Unknown && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            await pair.RunTicksSync(10);
            await Task.Delay(50);
        }

        Assert.That(data.GetStatus(WGGameHubSystem.DoomGame), Is.Not.EqualTo(WGGameDataStatus.Unknown),
            "the server never answered a queued player's game data request");

        // Leave the queue as it was for the next test.
        await server.WaitPost(() => cfg.SetCVar(CCVars.SoftMaxPlayers, 30));
        await pair.RunTicksSync(30);
        await client.WaitPost(() => states.RequestStateChange(screen));
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, bypass);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Presses and releases the left mouse button in the middle of a control.</summary>
    private static async Task Click(RobustIntegrationTest.ClientIntegrationInstance client, Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var middle = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            await client.DoGuiEvent(control, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, middle, default,
                middle.Position / control.UIScale - control.GlobalPosition, middle.Position - control.GlobalPixelPosition));
            await client.WaitRunTicks(1);
        }
    }

    private static IEnumerable<Control> Below(Control root)
    {
        return root.Children.SelectMany(child => Below(child).Prepend(child));
    }
}
