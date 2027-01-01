#nullable enable
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Contracts;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>What is on a board that stays open: its reader is sent every change without asking.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractPushTest
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public async Task AnOpenBoardHearsOfANewOffer()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();

        EntityUid board = default;
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            var grid = ContractFlowTest.Largest(server, central);
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(grid, 3.5f, 2.5f));
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Reader").Owner, mob);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => entMan.System<SharedUserInterfaceSystem>().OpenUi(board, WGContractBoardUiKey.Key, pair.Player!));
        for (var tick = 0; tick < 300 && Shown() == null; tick++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(Shown(), Is.Not.Null, "The board showed its reader nothing when it was opened.");

        // Each is posted once the one before has come through, so none rides in on another's push.
        for (var i = 0; i < 3; i++)
        {
            var id = 0;
            await server.WaitPost(() => id = contracts.PostOffer("WGContractCaelParcelRun")!.Id);
            for (var tick = 0; tick < 300 && Shown()?.Offers.Any(offer => offer.Id == id) != true; tick++)
            {
                await pair.RunTicksSync(1);
            }

            Assert.That(Shown()?.Offers.Select(offer => offer.Id), Does.Contain(id), $"Offer {i + 1} never reached the open board.");
        }

        await pair.CleanReturnAsync();
        return;

        // What the player's window was last sent.
        WGContractBoardState? Shown()
        {
            var there = client.EntMan.GetEntity(entMan.GetNetEntity(board));
            if (!client.EntMan.TryGetComponent(there, out UserInterfaceComponent? ui)
                || !ui.ClientOpenInterfaces.TryGetValue(WGContractBoardUiKey.Key, out var open))
                return null;

            var window = typeof(WGContractBoardBoundUserInterface).GetField("_window", Hidden)!.GetValue(open);
            return window == null ? null : (WGContractBoardState?) typeof(WGContractBoardWindow).GetField("_state", Hidden)!.GetValue(window);
        }
    }
}
