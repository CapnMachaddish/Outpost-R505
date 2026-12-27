#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server.Mind;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Verbs;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using ClientInputSystem = Robust.Client.GameObjects.InputSystem;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>What the pair's own player does with the mouse, sent from their client. The pair has to be connected and dirty.</summary>
public static class OniTestClient
{
    /// <summary>Puts the pair's player into a body, with a mind of their own.</summary>
    public static async Task Enter(TestPair pair, EntityUid body)
    {
        await pair.Server.WaitPost(() =>
        {
            var minds = pair.Server.System<MindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(pair.Player!.UserId).Owner, body);
        });
        await pair.RunTicksSync(15);
    }

    /// <summary>Uses the action of theirs that raises this event.</summary>
    public static async Task Act<T>(TestPair pair) where T : BaseActionEvent
    {
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var body = client.ResolveDependency<IPlayerManager>().LocalEntity!.Value;
            var action = client.System<SharedActionsSystem>().GetActions(body).FirstOrDefault(known => known.Comp.BaseEvent is T);
            Assert.That(client.EntMan.EntityExists(action.Id), Is.True, $"the player has no action for {typeof(T).Name}");
            client.EntMan.RaisePredictiveEvent(new RequestPerformActionEvent(client.EntMan.GetNetEntity(action.Id)));
        });
        await pair.RunTicksSync(5);
    }

    /// <summary>Clicks an alert on the right of the screen.</summary>
    public static async Task ClickAlert(TestPair pair, string alert)
    {
        await pair.Client.WaitPost(() => pair.Client.EntMan.RaisePredictiveEvent(new ClickAlertEvent(alert)));
        await pair.RunTicksSync(5);
    }

    /// <summary>Left-clicks someone or something.</summary>
    public static async Task Click(TestPair pair, EntityUid target)
    {
        var net = pair.Server.EntMan.GetNetEntity(target);
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await pair.Client.WaitPost(() =>
            {
                var client = pair.Client;
                var uid = client.EntMan.GetEntity(net);
                var input = client.ResolveDependency<IInputManager>();
                var message = new ClientFullInputCmdMessage(client.Timing.CurTick, client.Timing.TickFraction,
                    input.NetworkBindMap.KeyFunctionID(EngineKeyFunctions.Use))
                {
                    State = state,
                    Coordinates = client.EntMan.GetComponent<TransformComponent>(uid).Coordinates,
                    Uid = uid,
                };

                client.System<ClientInputSystem>().HandleInputCommand(client.ResolveDependency<IPlayerManager>().LocalSession!, EngineKeyFunctions.Use, message);
            });
            await pair.RunTicksSync(3);
        }
    }

    /// <summary>Presses or lets go of the right mouse button with the cursor over a spot.</summary>
    public static async Task RightButton(TestPair pair, EntityCoordinates at, BoundKeyState state)
    {
        var grid = pair.Server.EntMan.GetNetEntity(at.EntityId);
        await pair.Client.WaitPost(() =>
        {
            var client = pair.Client;
            var input = client.ResolveDependency<IInputManager>();
            var message = new ClientFullInputCmdMessage(client.Timing.CurTick, client.Timing.TickFraction,
                input.NetworkBindMap.KeyFunctionID(EngineKeyFunctions.UseSecondary))
            {
                State = state,
                Coordinates = new EntityCoordinates(client.EntMan.GetEntity(grid), at.Position),
            };

            client.System<ClientInputSystem>().HandleInputCommand(client.ResolveDependency<IPlayerManager>().LocalSession!, EngineKeyFunctions.UseSecondary, message);
        });
        await pair.RunTicksSync(5);
    }

    /// <summary>Picks a line off the right-click menu, named by its Fluent key.</summary>
    public static async Task Pick<T>(TestPair pair, EntityUid target, string key) where T : Verb, new()
    {
        Verb? found = null;
        await pair.Server.WaitAssertion(() =>
        {
            var text = Loc.GetString(key);
            var verbs = pair.Server.System<SharedVerbSystem>().GetLocalVerbs(target, pair.Player!.AttachedEntity!.Value, typeof(T));
            found = verbs.FirstOrDefault(verb => verb.Text == text);
            Assert.That(found, Is.Not.Null, $"the menu has no \"{text}\", only {string.Join(", ", verbs.Select(verb => verb.Text))}");
        });

        var net = pair.Server.EntMan.GetNetEntity(target);
        var asked = new T { Text = found!.Text, Icon = found.Icon, Priority = found.Priority, Category = found.Category };
        await pair.Client.WaitPost(() => pair.Client.EntMan.RaisePredictiveEvent(new ExecuteVerbEvent(net, asked)));
        await pair.RunTicksSync(5);
    }
}
