#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Systems;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Contracts;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>An Ironman's bounty share is held for them and handed over in cash once at a contracts board, not into their frozen account.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractCashTest
{
    [Test]
    public async Task IronmanIsPaidInCashAtABoard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var contracts = entMan.System<WGContractSystem>();
        var bounties = entMan.System<WGEncounterBountySystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var session = pair.Player!;
        EntityUid mob = default, board = default;

        await server.WaitPost(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(session.ContentData()?.Mind);
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            board = entMan.SpawnAttachedTo("WGContractBoard", map.GridCoords.Offset(new Vector2(1f, 0f)));
            minds.TransferTo(minds.CreateMind(session.UserId, "Test Ironman").Owner, mob);
            entMan.EnsureComponent<BankAccountComponent>(mob);
            entMan.EnsureComponent<IronmanComponent>(mob);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            int Cash() => hands.EnumerateHeld(mob).Sum(held => entMan.TryGetComponent<StackComponent>(held, out var stack) && stack.StackTypeId == "Credit" ? stack.Count : 0);

            var balance = entMan.GetComponent<BankAccountComponent>(mob).Balance;
            var holder = contracts.HolderOf(mob)!.Value;
            Assert.That(bounties.Deposit(session, 700), Is.True);
            Assert.That(contracts.Owed(holder), Is.EqualTo(700), "The bounty was not held for them.");
            Assert.That(entMan.GetComponent<BankAccountComponent>(mob).Balance, Is.EqualTo(balance), "The bounty went into a frozen account.");
            Assert.That(Cash(), Is.Zero, "Cash appeared away from a board.");

            entMan.EventBus.RaiseLocalEvent(board, new BoundUIOpenedEvent(WGContractBoardUiKey.Key, board, mob));
            Assert.That(Cash(), Is.EqualTo(700), "The board did not hand the money over.");
            Assert.That(contracts.Owed(holder), Is.Zero);

            entMan.EventBus.RaiseLocalEvent(board, new BoundUIOpenedEvent(WGContractBoardUiKey.Key, board, mob));
            Assert.That(Cash(), Is.EqualTo(700), "The board paid twice.");
        });

        await pair.CleanReturnAsync();
    }
}
