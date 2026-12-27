#nullable enable
using System;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.SectorServices;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.IdReissue;
using Content.Server._WG.Traders;
using Content.Server.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Traders;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>A cyborg's ID card stays one card, with its deed, whatever happens to it at a trader.</summary>
[TestFixture]
[TestOf(typeof(WGBorgIdCardServerSystem))]
public sealed class BorgSingleCardTest
{
    private const string Dealer = "WGTraderShipyard";
    private const string Shop = "WGTraderTools";
    private const string Gripper = "WGBorgModuleGripper";

    private sealed record Counter(EntityUid Trader, EntityUid Borg, EntityUid Gripper, EntityUid Card, EntityCoordinates Table);

    /// <summary>The shop gives the card back, and the cyborg picks it up again.</summary>
    [Test]
    public async Task CardComesBackFromShop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var counter = await PutCardDown(pair, Shop);
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var traders = entMan.System<TraderSystem>();
            var trader = Trader(entMan, counter);
            Assert.That(traders.TryStartConversation(trader, counter.Borg), Is.True);
            traders.EndConversation(trader, farewell: false);
            Assert.That(entMan.System<HandPlaceholderSystem>().WgTryPickup(counter.Borg, counter.Card), Is.True, "The cyborg can't take its card back.");
            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);
        });

        await Finish(pair);
    }

    /// <summary>The module is put away, swapped and brought back while the dealer holds a card with a deed on it.</summary>
    [Test]
    public async Task ModuleSwappedWhileDealerHoldsCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var counter = await PutCardDown(pair, Dealer);
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            entMan.AddComponent<ShuttleDeedComponent>(counter.Card);
            var traders = entMan.System<TraderSystem>();
            var trader = Trader(entMan, counter);
            Assert.That(traders.TryStartConversation(trader, counter.Borg), Is.True);
            Assert.That(traders.TryHoldConsoleId(trader, counter.Borg, out var held), Is.True, "The dealer refused the card.");
            Assert.That(held, Is.EqualTo(counter.Card));

            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);

            // Powered down and up again, as when an AI leaves and returns.
            var borgs = entMan.System<BorgSystem>();
            borgs.DisableAllModules(counter.Borg);
            borgs.InstallAllModules(counter.Borg);
            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);

            traders.EndConversation(trader, farewell: false);
            Assert.That(entMan.System<HandPlaceholderSystem>().WgTryPickup(counter.Borg, counter.Card), Is.True);
            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);
            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(counter.Card), Is.True, "The deed is gone.");
        });

        await Finish(pair);
    }

    /// <summary>A module that lost the empty hand of its card makes no second card while the first one is out.</summary>
    [Test]
    public async Task LostHandMakesNoSecondCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var counter = await PutCardDown(pair, Dealer);
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            entMan.System<BorgSystem>().UnselectModule(counter.Borg);
            var stowed = entMan.System<SharedContainerSystem>().GetContainer(counter.Gripper, "nf-droppable-items");
            var hand = stowed.ContainedEntities.Single(entMan.HasComponent<HandPlaceholderComponent>);
            entMan.DeleteEntity(hand);

            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);
            Assert.That(entMan.System<HandPlaceholderSystem>().WgTryPickup(counter.Borg, counter.Card), Is.True, "The cyborg has no hand for its card.");
            AssertOneCard(entMan, counter);
        });

        await Finish(pair);
    }

    /// <summary>A trader refuses someone else's card and leaves it where it is.</summary>
    [Test]
    public async Task RefusedCardStaysOne()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var counter = await PutCardDown(pair, Dealer);
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            entMan.RemoveComponent<IdCardOwnerComponent>(counter.Card);
            var traders = entMan.System<TraderSystem>();
            var trader = Trader(entMan, counter);
            Assert.That(traders.TryStartConversation(trader, counter.Borg), Is.True);
            Assert.That(traders.TryHoldConsoleId(trader, counter.Borg, out _), Is.False);
            traders.EndConversation(trader, farewell: false);
            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);
        });

        await Finish(pair);
    }

    /// <summary>A reissue replaces the cyborg's card on the counter, also after the cyborg was renamed.</summary>
    [Test]
    public async Task ReissueReplacesCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var counter = await PutCardDown(pair, Dealer);
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            entMan.System<MetaDataSystem>().SetEntityName(counter.Borg, "Renamed Unit");
            var reissue = entMan.System<WGIdReissueSystem>();
            Assert.That(reissue.TryQuote(counter.Trader, counter.Borg, 0f, TimeSpan.Zero, out var quote, out var error), Is.True, error);
            Assert.That(quote!.Lost, Does.Contain(counter.Card), "The old card would stay valid.");
            var printed = reissue.Reissue(counter.Borg, quote).Card;
            Assert.That(entMan.EntityExists(counter.Card), Is.False);
            Assert.That(entMan.EntityExists(printed), Is.True);
            Reselect(entMan, counter);
            Assert.That(entMan.Count<WGBorgIdCardComponent>(), Is.EqualTo(1));
        });

        await Finish(pair);
    }

    /// <summary>
    /// A blank card a cyborg picks up stays blank while the cyborg has a card of its own, wherever that lies. Once its own is
    /// destroyed, the blank becomes its card.
    /// </summary>
    [Test]
    public async Task BlankCardStaysBlank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var counter = await PutCardDown(pair, Dealer);
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var cards = entMan.System<WGBorgIdCardServerSystem>();
            var placeholders = entMan.System<HandPlaceholderSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var owners = entMan.System<IdCardOwnerSystem>();
            Assert.That(owners.IsOwnedBy(counter.Card, counter.Borg), Is.True, "Precondition: the cyborg's card is filed.");

            var blank = entMan.SpawnAttachedTo("WGBorgIdCard", counter.Table);
            var name = entMan.GetComponent<MetaDataComponent>(blank).EntityName;
            Assert.That(placeholders.WgTryPickup(counter.Borg, blank), Is.True);
            Reselect(entMan, counter);
            Assert.That(cards.IsBlank(blank), Is.True, "The blank card was filed or stamped.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(blank).EntityName, Is.EqualTo(name), "The blank card was renamed.");
            Assert.That(cards.IsOwnCard(counter.Borg, blank), Is.False);
            Assert.That(cards.IsOwnCard(counter.Borg, counter.Card), Is.True);

            Assert.That(hands.TryDrop(counter.Borg, blank), Is.True);
            entMan.DeleteEntity(counter.Card);
            Assert.That(placeholders.WgTryPickup(counter.Borg, blank), Is.True);
            Assert.That(cards.IsOwnCard(counter.Borg, blank), Is.True, "A cyborg whose card was destroyed can't use a blank one.");
            Assert.That(owners.IsOwnedBy(blank, counter.Borg), Is.True);
        });

        await Finish(pair);
    }

    /// <summary>An AI puts its cyborg's card on the counter, goes back to its core and returns.</summary>
    [Test]
    public async Task AiLeavesAndReturns()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var remotes = entMan.System<AiRemoteControlSystem>();
        EntityUid brain = default;
        EntityUid borg = default;
        EntityUid trader = default;
        Counter counter = default!;

        await server.WaitAssertion(() =>
        {
            for (var x = 1; x < 6; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            entMan.EnsureComponent<StationSectorServiceHostComponent>(entMan.Spawn());
            var core = entMan.SpawnAttachedTo("PlayerStationAiVessel", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain), Is.True);
            borg = entMan.SpawnAttachedTo("WGBorgAiShip", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            trader = entMan.SpawnAttachedTo(Dealer, new EntityCoordinates(map.Grid, 4.5f, 0.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, brain);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => remotes.AiTakeControl(brain, borg));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var subtype = server.ProtoMan.EnumeratePrototypes<BorgSubtypePrototype>().First(proto => proto.ParentBorgType.Id == "engineering");
            entMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage("engineering", subtype.ID)
            {
                Actor = borg,
                UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
            });
            counter = TakeOutCard(entMan, trader, borg, new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            AssertOneCard(entMan, counter);
            entMan.EventBus.RaiseLocalEvent(borg, new ReturnMindIntoAiEvent { Performer = borg });
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => remotes.AiTakeControl(brain, borg));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            entMan.System<BorgSystem>().InstallAllModules(borg);
            Reselect(entMan, counter);
            AssertOneCard(entMan, counter);
        });

        await Finish(pair);
    }

    /// <summary>A player's cyborg at a trader's table with its card on it.</summary>
    private static async Task<Counter> PutCardDown(TestPair pair, string traderProto)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var table = new EntityCoordinates(grid, 0.5f, -0.5f);
        EntityUid trader = default;
        EntityUid borg = default;
        Counter counter = default!;

        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.SetTile(grid, map.Grid.Comp, new Vector2i(0, -1), map.Tile.Tile);
            maps.SetTile(grid, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            entMan.EnsureComponent<StationSectorServiceHostComponent>(entMan.Spawn());

            trader = entMan.SpawnAttachedTo(traderProto, new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.SpawnAttachedTo("Table", table);
            borg = entMan.SpawnAttachedTo("BorgChassisEngineer", new EntityCoordinates(grid, 1.5f, 0.5f));
            var containers = entMan.System<SharedContainerSystem>();
            containers.Insert(entMan.SpawnAttachedTo("PowerCellHigh", table), containers.GetContainer(borg, "cell_slot"), force: true);

            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, borg);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            counter = TakeOutCard(entMan, trader, borg, table);
            entMan.System<TraderSystem>().RefreshTable(Trader(entMan, counter));
        });
        await pair.RunTicksSync(5);
        return counter;
    }

    private static Counter TakeOutCard(IEntityManager entMan, EntityUid trader, EntityUid borg, EntityCoordinates place)
    {
        var borgs = entMan.System<BorgSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        borgs.InstallAllModules(borg);
        borgs.UnselectModule(borg);
        var gripper = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.Single(module => Proto(entMan, module) == Gripper);
        borgs.SelectModule(borg, gripper);
        var card = hands.EnumerateHeld(borg).Single(entMan.HasComponent<WGBorgIdCardComponent>);
        Assert.That(hands.TryDrop(borg, card), Is.True, "The cyborg could not let go of its card.");
        entMan.System<SharedTransformSystem>().SetCoordinates(card, place);
        return new Counter(trader, borg, gripper, card, place);
    }

    private static Entity<TraderComponent> Trader(IEntityManager entMan, Counter counter)
    {
        return (counter.Trader, entMan.GetComponent<TraderComponent>(counter.Trader));
    }

    /// <summary>Puts the gripper away, takes another module out and goes back to the gripper.</summary>
    private static void Reselect(IEntityManager entMan, Counter counter)
    {
        var borgs = entMan.System<BorgSystem>();
        borgs.UnselectModule(counter.Borg);
        var other = entMan.GetComponent<BorgChassisComponent>(counter.Borg).ModuleContainer.ContainedEntities.First(module => module != counter.Gripper);
        borgs.SelectModule(counter.Borg, other);
        borgs.UnselectModule(counter.Borg);
        borgs.SelectModule(counter.Borg, counter.Gripper);
    }

    private static void AssertOneCard(IEntityManager entMan, Counter counter)
    {
        Assert.That(entMan.EntityExists(counter.Card), Is.True, "The card is gone.");
        Assert.That(entMan.Count<WGBorgIdCardComponent>(), Is.EqualTo(1), "There is a second card.");
    }

    private static string? Proto(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }

    /// <summary>A client still attached to a cyborg throws while the pair's cleanup deletes it.</summary>
    private static async Task Finish(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.System<SharedMindSystem>().WipeMind(pair.Player!.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }
}
