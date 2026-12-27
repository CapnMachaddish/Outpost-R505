using Content.Server._WG.WolfChem.Narcotics;
using Content.Server._WG.WolfChem.Neuroware;
using Content.Server.Body.Components;
using Content.Shared._Mono.ItemTax.Components;
using Content.Shared._WG.WolfChem.Narcotics.Delivery;
using Content.Shared._WG.WolfChem.Neuroware;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Contraband;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Narcotics;

/// <summary>
/// A snorted line and a bong hit each move their drug into the bloodstream, a baggie takes only powder and solid
/// drugs, a sealed vial keeps its contents in, and whatever holds a street drug is a narcotic at the market.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDeliverySystem))]
public sealed class DeliveryTest
{
    [Test]
    public async Task LineAndBongTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var delivery = server.System<WGDeliverySystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            var slots = server.System<ItemSlotsSystem>();

            FixedPoint2 InBlood(EntityUid mob, string reagent)
            {
                solutions.TryGetSolution(mob, BloodstreamComponent.DefaultChemicalsSolutionName, out _, out var chemicals);
                return chemicals!.GetTotalPrototypeQuantity(reagent);
            }

            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var baggie = entMan.SpawnAttachedTo("WGBaggieCocaine", map.GridCoords);
            var line = delivery.TryPlaceLine((baggie, entMan.GetComponent<WGBaggieComponent>(baggie)), user, map.GridCoords);
            Assert.That(line, Is.Not.Null);
            Assert.That(delivery.Snort((line!.Value, entMan.GetComponent<WGPowderLineComponent>(line.Value)), user), Is.True);
            Assert.That(InBlood(user, "WGCocaine"), Is.EqualTo(FixedPoint2.New(2.5)), "A line is 2.5 u.");

            var smoker = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var bong = entMan.SpawnAttachedTo("WGBongFilled", map.GridCoords);
            var rock = entMan.SpawnAttachedTo("WGCrackRock", map.GridCoords);
            var bongComp = entMan.GetComponent<WGBongComponent>(bong);
            Assert.That(delivery.Hit((bong, bongComp), smoker), Is.False, "An empty, unlit bong does nothing.");
            Assert.That(slots.TryInsert(bong, bongComp.Bowl, rock, null), Is.True, "Crack rocks fit the bowl.");
            Assert.That(delivery.TryLight((bong, bongComp), smoker), Is.True);
            Assert.That(delivery.Hit((bong, bongComp), smoker), Is.True);
            Assert.That(InBlood(smoker, "WGCrack"), Is.EqualTo(FixedPoint2.New(2.55)), "A hit draws 3 u and leaves 15% in the air.");

            Assert.That(delivery.Hit((bong, bongComp), smoker), Is.True);
            Assert.That(InBlood(smoker, "WGCrack"), Is.EqualTo(FixedPoint2.New(4.25)), "The last hit takes what's left.");
            Assert.That(bongComp.Lit, Is.False, "A spent bowl goes out.");

            // Dried leaves burn too, one from the stack at a time, and the sprite follows the bowl.
            var appearance = server.System<SharedAppearanceSystem>();
            var leafBong = entMan.SpawnAttachedTo("WGBongFilled", map.GridCoords);
            var leafComp = entMan.GetComponent<WGBongComponent>(leafBong);
            var leaves = entMan.SpawnAttachedTo("LeavesCannabisDried", map.GridCoords);
            server.System<SharedStackSystem>().SetCount(leaves, 3);
            Assert.That(slots.TryInsert(leafBong, leafComp.Bowl, leaves, null), Is.True, "Dried leaves fit the bowl.");
            Assert.That(entMan.GetComponent<StackComponent>(leaves).Count, Is.EqualTo(1), "Only one leaf is loaded.");
            Assert.That(appearance.TryGetData<bool>(leafBong, WGBongVisuals.Loaded, out var loaded) && loaded, Is.True);
            Assert.That(delivery.TryLight((leafBong, leafComp), smoker), Is.True);
            Assert.That(appearance.TryGetData<bool>(leafBong, WGBongVisuals.Lit, out var lit) && lit, Is.True);
            Assert.That(delivery.Hit((leafBong, leafComp), smoker), Is.True);
            Assert.That(InBlood(smoker, "THC"), Is.GreaterThan(FixedPoint2.Zero));

            var tobaccoBong = entMan.SpawnAttachedTo("WGBong", map.GridCoords);
            Assert.That(slots.TryInsert(tobaccoBong, entMan.GetComponent<WGBongComponent>(tobaccoBong).Bowl,
                entMan.SpawnAttachedTo("LeavesTobaccoDried", map.GridCoords), null), Is.True, "Dried tobacco fits too.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Solids are scooped in, come out to a free hand on use, and are set on a table when there's no powder.</summary>
    [Test]
    public async Task BaggieSolidsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            var interaction = server.System<SharedInteractionSystem>();
            var container = server.System<SharedContainerSystem>();

            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var baggie = entMan.SpawnAttachedTo("WGBaggie", map.GridCoords);
            var resin = entMan.SpawnAttachedTo("WGOpiumResin", map.GridCoords);
            var storage = entMan.GetComponent<StorageComponent>(baggie);
            Assert.That(hands.TryPickupAnyHand(user, baggie), Is.True);

            void UseOn(EntityUid target)
            {
                var ev = new AfterInteractEvent(user, baggie, target, map.GridCoords, true);
                entMan.EventBus.RaiseLocalEvent(baggie, ev);
            }

            UseOn(resin);
            Assert.That(storage.Container.Contains(resin), Is.True, "A loose solid is scooped in.");

            Assert.That(interaction.UseInHandInteraction(user, baggie), Is.True);
            Assert.That(hands.IsHolding(user, resin), Is.True, "Using the baggie takes the solid out to the free hand.");
            Assert.That(storage.Container.ContainedEntities, Is.Empty);

            Assert.That(hands.TryDrop(user, resin), Is.True);
            UseOn(resin);
            var table = entMan.SpawnAttachedTo("Table", map.GridCoords);
            UseOn(table);
            Assert.That(container.IsEntityInContainer(resin), Is.False, "With no powder, a solid is set on the table.");
            Assert.That(hands.IsHolding(user, baggie), Is.True, "The baggie stays in hand.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Anything holding a street drug, a beaker or a storage tank as much as a baggie, and a blank stick that takes a copy, is a
    /// narcotic like the ready-made ones: tagged, contraband and counted as stock. Emptied, or holding something
    /// harmless, it is not.
    /// </summary>
    [Test]
    public async Task FilledContainersAreNarcoticsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var tags = server.System<TagSystem>();

            bool Marked(EntityUid uid)
            {
                var tagged = tags.HasTag(uid, WGNarcoticGoodsSystem.Tag);
                Assert.That(entMan.HasComponent<WGNarcoticStockComponent>(uid), Is.EqualTo(tagged));
                Assert.That(entMan.HasComponent<ContrabandComponent>(uid), Is.EqualTo(tagged));
                Assert.That(entMan.HasComponent<ItemTaxComponent>(uid), Is.EqualTo(tagged));
                return tagged;
            }

            foreach (var (proto, solution, drug) in new[]
                     {
                         ("WGBaggie", "baggie", "WGHeroin"), ("WGVial", "beaker", "WGRedline"),
                         ("Beaker", "beaker", "WGCocaine"), ("Syringe", "injector", "WGHeroin"),
                         ("WaterTank", "tank", "WGHeroin"),
                     })
            {
                var holder = entMan.SpawnAttachedTo(proto, map.GridCoords);
                solutions.TryGetSolution(holder, solution, out var soln, out _);
                Assert.That(Marked(holder), Is.False, $"An empty {proto} is no narcotic.");

                solutions.TryAddReagent(soln!.Value, "Ephedrine", FixedPoint2.New(2));
                Assert.That(Marked(holder), Is.False, "Ephedrine isn't a street drug.");

                solutions.TryAddReagent(soln.Value, drug, FixedPoint2.New(5));
                Assert.That(Marked(holder), Is.True, $"A {proto} of {drug} is a narcotic.");

                solutions.RemoveAllSolution(soln.Value);
                Assert.That(Marked(holder), Is.False, "Emptied, it is clean again.");
            }

            // Ready-made products keep their marks whatever happens to the contents.
            var bought = entMan.SpawnAttachedTo("WGBaggieCocaine", map.GridCoords);
            Assert.That(Marked(bought), Is.True);
            solutions.TryGetSolution(bought, "baggie", out var boughtSoln, out _);
            solutions.RemoveAllSolution(boughtSoln!.Value);
            Assert.That(Marked(bought), Is.True);

            var brick = entMan.SpawnAttachedTo("WGHashBrick", map.GridCoords);
            solutions.TryGetSolution(brick, "food", out var brickSoln, out _);
            solutions.SplitSolution(brickSoln!.Value, FixedPoint2.New(1));
            Assert.That(Marked(brick), Is.False, "Hash is legal, and THC has no price to mark it by.");

            var neuroware = server.System<WGNeurowareSystem>();
            var source = entMan.SpawnAttachedTo("WGNeurowareStickWhiteline", map.GridCoords);
            var blank = entMan.SpawnAttachedTo("WGNeurowareStick", map.GridCoords);
            Assert.That(tags.HasTag(source, WGNarcoticGoodsSystem.Tag), Is.True);
            Assert.That(Marked(blank), Is.False, "A blank stick is no narcotic.");
            Assert.That(neuroware.TryCopy((source, entMan.GetComponent<WGNeurowareStickComponent>(source)),
                (blank, entMan.GetComponent<WGNeurowareStickComponent>(blank)), null), Is.True);
            Assert.That(Marked(blank), Is.True, "A copy is.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A baggie takes its listed powders and solid drugs and nothing else, a beaker click pours powder in and a
    /// table click lays it out, and a sealed vial won't pour.
    /// </summary>
    [Test]
    public async Task BaggieWhitelistTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var transfer = server.System<SolutionTransferSystem>();
            var hands = server.System<SharedHandsSystem>();
            var interaction = server.System<SharedInteractionSystem>();
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            // Clicks the baggie with a held beaker, as a player pours.
            EntityUid Pour(string reagent)
            {
                var beaker = entMan.SpawnAttachedTo("Beaker", map.GridCoords);
                var baggie = entMan.SpawnAttachedTo("WGBaggie", map.GridCoords);
                solutions.TryGetSolution(beaker, "beaker", out var from, out _);
                solutions.TryAddReagent(from!.Value, reagent, FixedPoint2.New(10));
                Assert.That(hands.TryPickupAnyHand(user, beaker), Is.True);
                interaction.InteractUsing(user, beaker, baggie, map.GridCoords);
                Assert.That(hands.TryDrop(user, beaker), Is.True);
                return baggie;
            }

            FixedPoint2 Powder(EntityUid baggie, string reagent)
            {
                solutions.TryGetSolution(baggie, "baggie", out _, out var powder);
                return powder!.GetTotalPrototypeQuantity(reagent);
            }

            var coke = Pour("WGCocaine");
            Assert.That(Powder(coke, "WGCocaine"), Is.EqualTo(FixedPoint2.New(10)), "Cocaine pours into a baggie.");
            Assert.That(entMan.GetComponent<StorageComponent>(coke).Container.ContainedEntities, Is.Empty,
                "The beaker isn't put in.");
            Assert.That(Powder(Pour("Water"), "Water"), Is.EqualTo(FixedPoint2.Zero), "Water doesn't.");

            var table = entMan.SpawnAttachedTo("Table", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, coke), Is.True);
            Assert.That(interaction.InteractUsing(user, coke, table, map.GridCoords), Is.True);
            Assert.That(Powder(coke, "WGCocaine"), Is.EqualTo(FixedPoint2.New(7.5)), "A table click lays a line.");
            Assert.That(hands.IsHolding(user, coke), Is.True, "The baggie stays in hand.");

            var storage = server.System<SharedStorageSystem>();
            var bag = entMan.SpawnAttachedTo("WGBaggie", map.GridCoords);
            foreach (var solid in new[] { "WGCrackRock", "WGHashBrick", "GroundCannabis", "FentanylSolidified" })
            {
                Assert.That(storage.CanInsert(bag, entMan.SpawnAttachedTo(solid, map.GridCoords), out _), Is.True,
                    $"{solid} fits a baggie.");
            }
            Assert.That(storage.CanInsert(bag, entMan.SpawnAttachedTo("WGBaggieCocaine", map.GridCoords), out _), Is.False,
                "A baggie doesn't take another baggie.");

            var openable = server.System<OpenableSystem>();
            var sealedVial = entMan.SpawnAttachedTo("WGVialRedline", map.GridCoords);
            var emptyVial = entMan.SpawnAttachedTo("WGVial", map.GridCoords);
            solutions.TryGetSolution(sealedVial, "beaker", out var vialFrom, out var vialSolution);
            solutions.TryGetSolution(emptyVial, "beaker", out var vialTo, out _);
            Assert.That(vialSolution!.GetTotalPrototypeQuantity("WGRedline"), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(openable.IsClosed(sealedVial), Is.True, "A filled vial comes sealed.");
            Assert.That(openable.IsClosed(emptyVial), Is.False, "An empty vial comes open to fill.");
            Assert.That(transfer.Transfer(user, sealedVial, vialFrom!.Value, emptyVial, vialTo!.Value, FixedPoint2.New(5)),
                Is.EqualTo(FixedPoint2.Zero), "A sealed vial won't pour.");
            openable.SetOpen(sealedVial, true);
            Assert.That(transfer.Transfer(user, sealedVial, vialFrom.Value, emptyVial, vialTo.Value, FixedPoint2.New(5)),
                Is.EqualTo(FixedPoint2.New(5)), "An opened one does.");
        });

        await pair.CleanReturnAsync();
    }
}
