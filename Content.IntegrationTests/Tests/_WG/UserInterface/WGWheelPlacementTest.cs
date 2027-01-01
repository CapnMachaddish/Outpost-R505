#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client._WG.UserInterface.Wheels;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Actions;
using Content.Shared.Silicons.StationAi;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.UserInterface;

/// <summary>A wheel opens by how its own action was used, whatever else is used before the server has opened it.</summary>
[TestFixture]
[TestOf(typeof(WGWheelPlacement))]
public sealed class WGWheelPlacementTest
{
    [Test]
    public async Task WheelKeepsItsOriginTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
            server.PlayerMan.SetAttachedEntity(pair.Player!, WGAiTestHelpers.SpawnAi(server.EntMan, map.GridCoords)));
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var ai = client.AttachedEntity!.Value;
            var system = client.EntMan.System<SharedActionsSystem>();
            var actions = client.EntMan.GetComponent<ActionsComponent>(ai).Actions
                .Select(action => system.TryGetActionData(action, out var data) ? data : null)
                .OfType<BaseActionComponent>()
                .ToList();
            var wheel = actions.Single(action => action.BaseEvent is WGAiHologramActionEvent);
            var other = actions.Single(action => action.BaseEvent is JumpToCoreEvent);
            var bar = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ActionUIController>();

            bar.WgNoteUse(wheel, true);
            bar.WgNoteUse(other, false);
            Assert.That(bar.WgTakeClick(ai), Is.True, "Another action's hotkey sent a clicked wheel to the mouse.");
            Assert.That(bar.WgTakeClick(ai), Is.False, "A wheel that has opened decides about the next one.");

            bar.WgNoteUse(wheel, false);
            bar.WgNoteUse(other, true);
            Assert.That(bar.WgTakeClick(ai), Is.False, "Another action's click sent a wheel opened by hotkey to the middle.");
        });

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}
