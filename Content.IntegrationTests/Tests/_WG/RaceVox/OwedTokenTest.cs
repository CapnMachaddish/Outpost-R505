#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceVox.OwedToken;
using Content.Server.Cargo.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Stacks;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

#pragma warning disable RA0002 // reads what a token says

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A token takes a sheet and says who owes what, three at most, and comes out of a deposit box the same for its maker to settle.</summary>
[TestFixture]
[TestOf(typeof(WGOwedTokenSystem))]
public sealed class OwedTokenTest
{
    private const string Maker = "WGVoxTokenTestMaker";
    private const string Stranger = "WGVoxTokenTestStranger";
    private const string Giver = "WGVoxTokenTestGiver";
    private const string OldToken = "WGVoxTokenTestOldToken";
    private const string BoxProto = "SafetyDepositBoxSmall";

    // Bodies that know their character, as a player's does once they spawn.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobVox
  id: WGVoxTokenTestMaker
  components:
  - type: WGTokenMaker
    profile: 77
    scratchTime: 1

- type: entity
  parent: MobVox
  id: WGVoxTokenTestStranger
  components:
  - type: WGTokenMaker
    profile: 78
    scratchTime: 1

- type: entity
  parent: MobVox
  id: WGVoxTokenTestGiver
  components:
  - type: WGTokenMaker
    profile: 79
    scratchTime: 1

- type: entity
  parent: WGOwedToken
  id: WGVoxTokenTestOldToken
  components:
  - type: WGOwedToken
    maker: Skreek
    favour: one meal
    makerProfile: 79
    round: -5
    biteTime: 1
";

    [Test]
    public async Task ATokenTakesASheetAndThreeAreTheMost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.VoxDeck(pair);
        var tokens = entMan.System<WGOwedTokenSystem>();
        EntityUid steel = default;
        Entity<WGTokenMakerComponent> maker = default;

        await server.WaitAssertion(() =>
        {
            var vox = VoxTestKit.Place(entMan, map, Giver, 1, 1);
            maker = (vox, entMan.GetComponent<WGTokenMakerComponent>(vox));
            Assert.That(tokens.TryScratch(maker, "one meal"), Is.False, "it scratched into thin air");

            steel = VoxTestKit.Place(entMan, map, "SheetSteel10", 1, 1);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(vox, steel), Is.True);
            Assert.That(tokens.TryScratch(maker, "  "), Is.False, "it took an empty promise");
        });

        for (var i = 0; i < 3; i++)
        {
            await server.WaitAssertion(() => Assert.That(tokens.TryScratch(maker, "[color=red]one repair[/color]\n" + new string('x', 80)), Is.True));
            await pair.RunSeconds(1.5f);
        }

        await server.WaitAssertion(() =>
        {
            var made = Tokens(entMan);
            Assert.That(made, Has.Count.EqualTo(3));
            Assert.That(entMan.GetComponent<StackComponent>(steel).Count, Is.EqualTo(7));
            var token = made[0].Comp;
            Assert.That(token.Favour, Does.StartWith("one repair x").And.Length.EqualTo(60));
            Assert.That(token.Maker, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(maker.Owner).EntityName));
            Assert.That(token.Day, Is.Not.Empty);
            Assert.That(entMan.System<PricingSystem>().GetPrice(made[0].Owner), Is.Zero, "a promise has a price");
            Assert.That(tokens.TryScratch(maker, "one more"), Is.False, "it gave a fourth promise");

            foreach (var lost in made)
            {
                entMan.DeleteEntity(lost.Owner);
            }

            Assert.That(tokens.Unpaid(79), Is.EqualTo(3));
            Assert.That(tokens.TryScratch(maker, "one more"), Is.False, "losing the tokens freed their places");

            var old = VoxTestKit.Place(entMan, map, OldToken, 1, 1);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(maker.Owner, old), Is.True);
            Assert.That(tokens.TryBite((old, entMan.GetComponent<WGOwedTokenComponent>(old)), maker), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Tokens(entMan).Single().Comp.Settled, Is.True);
            Assert.That(tokens.Unpaid(79), Is.EqualTo(3), "a debt from another round freed a place in this one");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADepositBoxGivesItBackForItsMakerToSettle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var tokens = entMan.System<WGOwedTokenSystem>();
        var map = await VoxTestKit.VoxDeck(pair);
        var user = pair.Player!.UserId;
        EntityUid player = default, console = default;
        Entity<WGTokenMakerComponent> maker = default;
        var character = 0;
        var round = 0;

        await server.WaitAssertion(() =>
        {
            console = VoxTestKit.Place(entMan, map, "SafetyDepositConsole", 5, 1);
            player = VoxTestKit.Place(entMan, map, "MobHuman", 4, 1);
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(user).Owner, player);
            character = server.ResolveDependency<IServerPreferencesManager>().GetPreferences(user).SelectedCharacterIndex;
            round = entMan.System<GameTicker>().RoundId;

            var vox = VoxTestKit.Place(entMan, map, Maker, 1, 1);
            maker = (vox, entMan.GetComponent<WGTokenMakerComponent>(vox));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(vox, VoxTestKit.Place(entMan, map, "SheetSteel10", 1, 1)), Is.True);
            Assert.That(tokens.TryScratch(maker, "one ride: \"home\" #7"), Is.True);
        });
        await pair.RunSeconds(1.5f);

        var boxId = (await db.PurchaseSafetyDepositBox(user.UserId, character, "Tester", BoxProto)).BoxId;
        await db.ClearSafetyDepositBoxItems(boxId, round);
        var name = string.Empty;
        var day = string.Empty;
        await server.WaitAssertion(() =>
        {
            var token = Tokens(entMan).Single();
            name = token.Comp.Maker;
            day = token.Comp.Day;

            var box = VoxTestKit.Place(entMan, map, BoxProto, 4, 1);
            var comp = entMan.EnsureComponent<SafetyDepositBoxComponent>(box);
            comp.BoxId = boxId;
            comp.OwnerId = user.UserId;
            comp.CharacterIndex = character;
            Assert.That(entMan.System<SharedStorageSystem>().Insert(box, token.Owner, out _, playSound: false), Is.True, "the box refuses a token");
            Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(console, entMan.GetComponent<SafetyDepositConsoleComponent>(console).BoxSlot, box, null), Is.True);

            // The body that made it is gone by the next round.
            entMan.DeleteEntity(maker.Owner);
            entMan.EventBus.RaiseLocalEvent(console, new SafetyDepositDepositMessage { Actor = player });
        });
        await pair.RunTicksSync(10);

        Assert.That((await db.GetSafetyDepositBox(boxId))!.Items, Has.Count.EqualTo(1), "the token wasn't saved");
        await server.WaitAssertion(() =>
        {
            Assert.That(Tokens(entMan), Is.Empty);
            Assert.That(tokens.Unpaid(77), Is.EqualTo(1), "a stored token isn't owed any more");
            entMan.EventBus.RaiseLocalEvent(console, new SafetyDepositWithdrawMessage(boxId) { Actor = player });
        });
        await pair.RunTicksSync(10);

        Entity<WGOwedTokenComponent> loaded = default;
        await server.WaitAssertion(() =>
        {
            loaded = Tokens(entMan).Single();
            var token = loaded.Comp!;
            Assert.That(token.Maker, Is.EqualTo(name).And.Not.Empty);
            Assert.That(token.Favour, Is.EqualTo("one ride: \"home\" #7"));
            Assert.That(token.Day, Is.EqualTo(day).And.Not.Empty);
            Assert.That(token.Settled, Is.False);

            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.TryRemoveFromContainer(loaded.Owner, force: true), Is.True);
            var stranger = VoxTestKit.Place(entMan, map, Stranger, 2, 2);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(stranger, loaded.Owner), Is.True);
            Assert.That(tokens.TryBite(loaded, (stranger, entMan.GetComponent<WGTokenMakerComponent>(stranger))), Is.False, "someone else settled the debt");
            Assert.That(containers.TryRemoveFromContainer(loaded.Owner, force: true), Is.True);

            var later = VoxTestKit.Place(entMan, map, Maker, 1, 1);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(later, loaded.Owner), Is.True);
            Assert.That(tokens.TryBite(loaded, (later, entMan.GetComponent<WGTokenMakerComponent>(later))), Is.True, "its maker isn't known in a later round");
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var bitten = Tokens(entMan).Single();
            Assert.That(bitten.Comp.Settled, Is.True);
            Assert.That(bitten.Comp.Favour, Is.EqualTo("one ride: \"home\" #7"));
            Assert.That(tokens.Unpaid(77), Is.Zero);
        });

        await db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    private static List<Entity<WGOwedTokenComponent>> Tokens(IEntityManager entMan)
    {
        var found = new List<Entity<WGOwedTokenComponent>>();
        var query = entMan.AllEntityQueryEnumerator<WGOwedTokenComponent>();
        while (query.MoveNext(out var uid, out var token))
        {
            found.Add((uid, token));
        }

        return found;
    }
}
