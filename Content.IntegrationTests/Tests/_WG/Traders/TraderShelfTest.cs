#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Traders;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.Traders;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Traders;

/// <summary>Shops whose shelves run out and fill up again, and keepers who buy goods.</summary>
[TestFixture]
public sealed class TraderShelfTest
{
    private const string Keeper = "WGDenKeeperSeeds";
    private const string Seed = "WheatSeeds";

    [Test]
    public void TheLastOneCostsTheMost()
    {
        Assert.That(TraderShopSystem.ShelfPrice(100, 10, 10, 0.6f), Is.EqualTo(100));
        Assert.That(TraderShopSystem.ShelfPrice(100, 5, 10, 0.6f), Is.EqualTo(130));
        Assert.That(Enumerable.Range(0, 11).Select(left => TraderShopSystem.ShelfPrice(37, left, 10, 0.6f)), Is.Ordered.Descending);
        var want = new TraderWant { Most = 10, Rate = 0.25f };
        Assert.That(TraderBuyerSystem.Rate(want, 0, 1f), Is.EqualTo(0.5f).Within(0.001f));
        Assert.That(TraderBuyerSystem.Rate(want, 10, 1f), Is.EqualTo(0.25f).Within(0.001f));
    }

    private static async Task<(EntityUid Keeper, EntityUid Customer, EntityCoordinates Counter)> SetUp(TestPair pair, TestMapData map)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid keeper = default, customer = default;
        var counter = new EntityCoordinates(map.Grid.Owner, 0.5f, -0.5f);
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = -4; x < 5; x++)
            for (var y = -4; y < 5; y++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            entMan.SpawnAttachedTo("Table", counter);
            keeper = entMan.SpawnAttachedTo(Keeper, new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            customer = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, 1.5f, -1.5f));
            server.System<TraderSystem>().RefreshTable((keeper, entMan.GetComponent<TraderComponent>(keeper)));
        });
        await server.WaitRunTicks(2);
        return (keeper, customer, counter);
    }

    private static List<(EntityUid Uid, int Count)> OnCounter(TestPair pair, EntityUid keeper, string stack)
    {
        var entMan = pair.Server.EntMan;
        return pair.Server.System<TraderSystem>().GetZoneItems((keeper, entMan.GetComponent<TraderComponent>(keeper)))
            .Where(item => !entMan.IsQueuedForDeletion(item) && entMan.TryGetComponent<StackComponent>(item, out var comp) && comp.StackTypeId == stack)
            .Select(item => (item, entMan.GetComponent<StackComponent>(item).Count)).ToList();
    }

    [Test]
    public async Task ShelvesRunOutAndFillUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var (keeper, customer, counter) = await SetUp(pair, map);
        await server.WaitAssertion(() =>
        {
            var shops = server.System<TraderShopSystem>();
            var shop = (keeper, entMan.GetComponent<TraderShopComponent>(keeper));
            var shelf = entMan.GetComponent<TraderShelfComponent>(keeper);
            var trader = (keeper, entMan.GetComponent<TraderComponent>(keeper));
            Assert.That(shops.GetStock(shop), Is.Not.Empty);
            var left = shop.Item2.Limited!;
            Assert.That(left[Seed], Is.InRange(4, 8), "it opens at least half full");

            left[Seed] = 8;
            var price = shops.GetStock(shop).Single(entry => entry.Item == Seed).Price;
            var cash = entMan.SpawnAttachedTo("SpaceCash", counter);
            server.System<SharedStackSystem>().SetCount(cash, 100000);
            Assert.That(shops.TryCheckout(shop, trader, customer, new Dictionary<string, int> { [Seed] = 9 }), Is.False, "there are only eight");
            Assert.That(shops.TryCheckout(shop, trader, customer, new Dictionary<string, int> { [Seed] = 7 }), Is.True);
            Assert.That(left[Seed], Is.EqualTo(1));
            Assert.That(shops.GetStock(shop).Single(entry => entry.Item == Seed).Price, Is.GreaterThan(price), "the last one costs more");

            left[Seed] = 0;
            Assert.That(shops.GetStock(shop).Any(entry => entry.Item == Seed), Is.False, "an empty shelf shows nothing");

            // Half the time it takes, in two steps.
            for (var i = 0; i < 2; i++)
            {
                shelf.FilledAt -= TimeSpan.FromHours(shelf.FillHours / 4);
                shops.GetStock(shop);
            }

            Assert.That(left[Seed], Is.EqualTo(4));
            shelf.FilledAt -= TimeSpan.FromHours(100);
            Assert.That(shops.GetStock(shop).Single(entry => entry.Item == Seed).Price, Is.EqualTo(price));
            Assert.That(left[Seed], Is.EqualTo(8), "no more than fits");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AKeeperBuysUntilTheyHaveEnough()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var (keeper, customer, counter) = await SetUp(pair, map);
        var buyers = server.System<TraderBuyerSystem>();
        var buyer = (keeper, entMan.GetComponent<TraderBuyerComponent>(keeper));
        var offered = 0;
        var earned = 0;

        void Ask()
        {
            var action = new TraderActionEvent(keeper, customer, TraderAction.SellGoods, null);
            entMan.EventBus.RaiseLocalEvent(keeper, ref action);
            Assert.That(action.Handled, Is.True);
        }

        void Answer(bool yes)
        {
            var confirmed = new TraderConfirmedEvent(keeper, customer, yes);
            entMan.EventBus.RaiseLocalEvent(keeper, ref confirmed);
        }

        EntityUid wrench = default;
        var carrots = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            Ask();
            Assert.That(buyer.Item2.Offered, Is.Null, "there is nothing on the counter");
            wrench = entMan.SpawnAttachedTo("Wrench", counter);
            Ask();
            Assert.That(buyer.Item2.Offered, Is.Null, "nobody here wants a wrench");

            for (var i = 0; i < 3; i++)
            {
                carrots.Add(entMan.SpawnAttachedTo("FoodCarrot", counter));
            }

            var offers = buyers.Offers(buyer, (keeper, entMan.GetComponent<TraderComponent>(keeper)));
            Assert.That(offers, Has.Count.EqualTo(3));
            Assert.That(offers.Select(offer => offer.Money), Is.Ordered.Descending);
            Ask();
            offered = buyer.Item2.Offered ?? 0;
            Assert.That(offered, Is.EqualTo(offers.Sum(offer => offer.Money)).And.GreaterThan(0));
            Answer(false);
            Assert.That(buyer.Item2.Offered, Is.Null);

            // One is taken back while they think.
            Ask();
            entMan.DeleteEntity(carrots[2]);
            Answer(true);
            Assert.That(entMan.IsQueuedForDeletion(carrots[0]), Is.False, "the offer was for three");
            Ask();
            offered = buyer.Item2.Offered!.Value;
            Answer(true);
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(carrots[0]) && entMan.Deleted(carrots[1]), Is.True);
            Assert.That(entMan.Deleted(wrench), Is.False, "what they don't want stays");
            Assert.That(OnCounter(pair, keeper, "Credit").Sum(stack => stack.Count), Is.EqualTo(offered));

            var want = buyer.Item2.Wants[0];
            Assert.That(want.Has, Is.EqualTo(2).Within(0.1));
            want.Has = want.Most;
            entMan.SpawnAttachedTo("FoodCarrot", counter);
            Ask();
            Assert.That(buyer.Item2.Offered, Is.Null, "they have enough");
            buyer.Item2.UsedAt -= TimeSpan.FromHours(buyer.Item2.UseHours);
            Ask();
            Assert.That(buyer.Item2.Offered, Is.Not.Null, "they have used them up");

            // Time passes while the customer thinks, and something else is put down. The offer stands, for what it was made for.
            want.Has = want.Most / 2f;
            Ask();
            offered = buyer.Item2.Offered!.Value;
            carrots = buyer.Item2.Goods.ConvertAll(offer => offer.Item);
            Assert.That(carrots, Has.Count.EqualTo(1));
            buyer.Item2.UsedAt -= TimeSpan.FromHours(buyer.Item2.UseHours / 4);
            carrots.Add(entMan.SpawnAttachedTo("FoodCarrot", counter));
            earned = OnCounter(pair, keeper, "Credit").Sum(stack => stack.Count);
            Answer(true);
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That((entMan.Deleted(carrots[0]), entMan.Deleted(carrots[1])), Is.EqualTo((true, false)));
            Assert.That(OnCounter(pair, keeper, "Credit").Sum(stack => stack.Count), Is.EqualTo(earned + offered));

            // A note in it has no price and would still be gone with it.
            var containers = server.System<SharedContainerSystem>();
            var inside = containers.EnsureContainer<Container>(carrots[1], "test");
            var note = entMan.SpawnAttachedTo("Paper", counter);
            Assert.That(containers.Insert(note, inside), Is.True);
            Ask();
            Assert.That(buyer.Item2.Offered, Is.Null, "it holds something");
            Assert.That(containers.Remove(note, inside), Is.True);
            Ask();
            Assert.That(buyer.Item2.Offered, Is.Not.Null);
            Assert.That(containers.Insert(note, inside), Is.True);
            Answer(true);
            Assert.That(entMan.IsQueuedForDeletion(carrots[1]), Is.False, "somebody put it in meanwhile");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Nobody gets rich by carrying goods from one counter to the next.</summary>
    [Test]
    public async Task NoShopFeedsAnother()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var shops = server.System<TraderShopSystem>();
            var pricing = server.System<PricingSystem>();
            var keepers = server.ProtoMan.EnumeratePrototypes<EntityPrototype>().Where(proto => !proto.Abstract && proto.TryComp<TraderBuyerComponent>(out _, factory)).ToList();
            Assert.That(keepers, Has.Count.GreaterThanOrEqualTo(6));
            Assert.Multiple(() =>
            {
                var most = keepers.Max(proto =>
                {
                    proto.TryComp<TraderBuyerComponent>(out var buyer, factory);
                    return buyer!.Wants.Max(want => TraderBuyerSystem.Rate(want, 0, buyer.Eager));
                });
                foreach (var proto in keepers)
                {
                    proto.TryComp<TraderShopComponent>(out var shop, factory);
                    foreach (var vendor in shop!.Vendors)
                    {
                        Assert.That(shops.TryGetVendor(vendor, out var vend, out var modifier), Is.True, $"{proto.ID}: {vendor}");
                        foreach (var id in server.ProtoMan.Index<Content.Shared.VendingMachines.VendingMachineInventoryPrototype>(vend.PackPrototypeId).StartingInventory.Keys)
                        {
                            var item = server.ProtoMan.Index<EntityPrototype>(id);
                            Assert.That(shops.GetPrice(item, vend, modifier), Is.GreaterThan(pricing.GetEstimatedPrice(item) * most), $"{proto.ID} sells {id} for less than somebody pays for it");
                        }
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }
}
