using Content.IntegrationTests.Tests._WG.EngineCompat;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Xenobiology;
using Content.Server.Body.Systems;
using Content.Shared._WG.Xenobiology.Bounties;
using Content.Shared._WG.Xenobiology.Components;
using Content.Shared._WG.Xenobiology.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Climbing.Events;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Xenobiology;

/// <summary>
/// Goob xenobiology on Wolfgate: breeding, extract reactions, grinding, latching and bounties.
/// </summary>
[TestFixture]
public sealed class XenobiologyTest
{
    private static readonly ProtoId<Content.Shared.VendingMachines.VendingMachineInventoryPrototype> WGWolfgateVendInventoryProto = "WGWolfgateVendInventory";
    private static readonly ProtoId<XenobiologyBountyPrototype> BountyExtractAnyThreeProto = "BountyExtractAnyThree";

    private const string GreyPending = "MobSlimeXenobioBabyGrey";

    /// <summary>Whether an entity is on the test's own map; other tests on a pooled server may leave slimes elsewhere.</summary>
    private static bool OnMap(IEntityManager entities, EntityUid uid, Robust.Shared.Map.MapId map)
    {
        return entities.GetComponent<TransformComponent>(uid).MapID == map;
    }

    private static EntityUid SpawnGrey(IEntityManager entities, Robust.Shared.Map.EntityCoordinates coords)
    {
        var before = entities.EntityQuery<SlimeComponent>().Select(s => s.Uid()).ToHashSet();
        var marker = entities.SpawnAttachedTo(GreyPending, coords);
        entities.System<XenobiologySystem>().SpawnPending((marker, entities.GetComponent<PendingSlimeSpawnComponent>(marker)));
        return entities.EntityQuery<SlimeComponent>().Select(s => s.Uid()).Single(uid => !before.Contains(uid));
    }

    /// <summary>Report 400: monkeys are Passive, and a slime has to count them as prey to be fed one.</summary>
    [Test]
    public async Task SlimesHuntPassiveMobs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var slime = SpawnGrey(entities, map.GridCoords);
            var monkey = entities.SpawnAttachedTo("MobMonkey", map.GridCoords.Offset(new Vector2(1f, 0)));
            var factions = entities.System<Content.Shared.NPC.Systems.NpcFactionSystem>();
            Assert.That(factions.GetNearbyHostiles(slime, 5f), Does.Contain(monkey));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 400: a split makes at least two slimes, however low the offspring roll, so it can't read as a colour change.</summary>
    [Test]
    public async Task MitosisAlwaysMakesAtLeastTwo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var slime = SpawnGrey(entities, map.GridCoords);
            var comp = entities.GetComponent<SlimeComponent>(slime);
            comp.MaxOffspring = 1;
            entities.System<XenobiologySystem>().DoMitosis((slime, comp));

            var children = entities.EntityQuery<SlimeComponent>().Where(s => s.Uid() != slime && OnMap(entities, s.Uid(), map.MapId)).Select(s => s.Uid()).ToList();
            Assert.That(children, Has.Count.EqualTo(XenobiologySystem.MinOffspring));
            foreach (var child in children)
            {
                entities.DeleteEntity(child);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A latched slime sucked into a xenovac tank stays in the tank, not stuck unreachable on the tile.</summary>
    [Test]
    public async Task LatchedSlimeStaysInTheTank()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        await server.WaitAssertion(() =>
        {
            var containers = entities.System<SharedContainerSystem>();
            var latch = entities.System<SlimeLatchSystem>();
            var slime = SpawnGrey(entities, map.GridCoords);
            var victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var tank = entities.SpawnAttachedTo("ClothingBackpackXenoBioTank", map.GridCoords);
            var ent = new Entity<SlimeComponent>(slime, entities.GetComponent<SlimeComponent>(slime));

            latch.Latch(ent, victim);
            Assert.That(latch.IsLatched(ent), "The slime didn't latch.");

            Assert.That(containers.Insert(slime, entities.GetComponent<XenoVacuumTankComponent>(tank).StorageTank), "The tank refused the slime.");

            Assert.Multiple(() =>
            {
                Assert.That(latch.IsLatched(ent), Is.False, "The slime stayed latched inside the tank.");
                Assert.That(entities.GetComponent<TransformComponent>(slime).ParentUid, Is.EqualTo(tank), "Unlatching pulled the slime out of the tank.");
                Assert.That(containers.IsEntityInContainer(slime), "The slime isn't in the tank.");
                Assert.That(latch.CanLatch(ent, victim), Is.False, "A slime in a tank can still latch.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The xenovac clears up a dead monkey or kobold and refuses a living one.</summary>
    [TestCase("MobMonkey")]
    [TestCase("MobKobold")]
    public async Task XenovacTakesOnlyDeadMonkeys(string mob)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        EntityUid user = default, target = default, nozzle = default, tank = default;

        void Suck()
        {
            entities.EventBus.RaiseLocalEvent(nozzle, new AfterInteractEvent(user, nozzle, target, map.GridCoords, true));
        }

        bool Stored() => entities.GetComponent<XenoVacuumTankComponent>(tank).StorageTank.Contains(target);

        await server.WaitAssertion(() =>
        {
            var hands = entities.System<SharedHandsSystem>();
            user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            target = entities.SpawnAttachedTo(mob, map.GridCoords);
            nozzle = entities.SpawnAttachedTo("WeaponXenoVacNozzle", map.GridCoords);
            tank = entities.SpawnAttachedTo("ClothingBackpackXenoBioTank", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, nozzle) && hands.TryPickupAnyHand(user, tank), Is.True);

            Suck();
            Assert.That(Stored(), Is.False, "It took a living one.");
            entities.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Suck();
            Assert.That(Stored(), Is.True, "It refused a dead one.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlimesGrowAndSplitIntoTheirBreeds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        EntityUid slime = default;
        await server.WaitPost(() =>
        {
            slime = SpawnGrey(entities, map.GridCoords);
            var comp = entities.GetComponent<SlimeComponent>(slime);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Breed.Id, Is.EqualTo("GreyMutation"));
                Assert.That(entities.GetComponent<MetaDataComponent>(slime).EntityName, Does.Contain("grey slime"));
                Assert.That(entities.GetComponent<MobGrowthComponent>(slime).IsFirstStage, Is.True);
            });

            entities.System<HungerSystem>().SetHunger(slime, 100f);
        });

        await server.WaitRunTicks(120);
        await server.WaitAssertion(() =>
        {
            var growth = entities.GetComponent<MobGrowthComponent>(slime);
            Assert.That(growth.CurrentStage, Is.EqualTo("adult"), "A fed baby grows into an adult.");

            var comp = entities.GetComponent<SlimeComponent>(slime);
            comp.MutationChance = 1f;
            var mutations = comp.PotentialMutations.ToHashSet();
            entities.System<XenobiologySystem>().DoMitosis((slime, comp));

            var children = entities.EntityQuery<SlimeComponent>().Where(s => s.Uid() != slime && OnMap(entities, s.Uid(), map.MapId)).ToList();
            Assert.That(children, Is.Not.Empty);
            Assert.That(children.Select(c => c.Breed), Is.All.Matches<ProtoId<Content.Shared._WG.Xenobiology.BreedPrototype>>(b => mutations.Contains(b)),
                "At full mutation chance every child is one of the parent's mutations.");

            foreach (var child in children)
            {
                Assert.That(protos.Index(child.Breed).BreedName, Is.EqualTo(entities.GetComponent<MobGrowthComponent>(child.Uid()).BaseEntityName));
                entities.DeleteEntity(child.Uid());
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExtractsReactOnceToTheirReagents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        EntityUid reagentExtract = default, spawnExtract = default;
        await server.WaitPost(() =>
        {
            var reactive = entities.System<ReactiveSystem>();
            reagentExtract = entities.SpawnAttachedTo("GreySlimeExtract", map.GridCoords);
            spawnExtract = entities.SpawnAttachedTo("GreySlimeExtract", map.GridCoords);

            reactive.DoEntityReaction(reagentExtract, new Solution("Water", FixedPoint2.New(5)), ReactionMethod.Injection);
            reactive.DoEntityReaction(spawnExtract, new Solution("Blood", FixedPoint2.New(5)), ReactionMethod.Injection);
            // A spent extract no longer reacts.
            reactive.DoEntityReaction(reagentExtract, new Solution("Blood", FixedPoint2.New(5)), ReactionMethod.Injection);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var solutions = entities.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(reagentExtract, "extract", out _, out var solution), Is.True);
            var cubes = entities.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "MonkeyCube" && OnMap(entities, m.Owner, map.MapId));

            Assert.Multiple(() =>
            {
                Assert.That(solution!.GetTotalPrototypeQuantity("Epinephrine"), Is.EqualTo(FixedPoint2.New(15)),
                    "Water makes the grey extract fill with epinephrine.");
                Assert.That(entities.GetComponent<SlimeExtractComponent>(reagentExtract).Spent, Is.True);
                Assert.That(entities.HasComponent<ReactiveComponent>(reagentExtract), Is.False);
                Assert.That(entities.Deleted(spawnExtract) || entities.IsQueuedForDeletion(spawnExtract), Is.True,
                    "Blood makes monkey cubes and uses the extract up.");
                Assert.That(cubes, Is.EqualTo(3), "Three monkey cubes from the blood, none from the spent extract.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The adamantine extract's plasteel stays below what mining makes.</summary>
    [Test]
    public async Task AdamantineExtractMakesTwoPlasteel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        await server.WaitPost(() =>
        {
            var extract = entities.SpawnAttachedTo("AdamantineSlimeExtract", map.GridCoords);
            entities.System<ReactiveSystem>().DoEntityReaction(extract, new Solution("Plasma", FixedPoint2.New(5)), ReactionMethod.Injection);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var sheets = entities.EntityQuery<Content.Shared.Stacks.StackComponent>()
                .Where(s => s.StackTypeId == "Plasteel" && OnMap(entities, s.Owner, map.MapId))
                .Sum(s => s.Count);
            Assert.That(sheets, Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GrinderTurnsDeadSlimesIntoExtracts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        EntityUid grinder = default;
        var produced = 0;
        await server.WaitPost(() =>
        {
            grinder = entities.SpawnAttachedTo("SlimeGrinder", map.GridCoords);
            // No power net on the test map; a grinder without a receiver always runs.
            entities.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(grinder);
        });

        await server.WaitRunTicks(5);
        await server.WaitPost(() =>
        {
            Assert.That(entities.GetComponent<TransformComponent>(grinder).Anchored, Is.True);
            var slime = SpawnGrey(entities, map.GridCoords);
            produced = entities.GetComponent<SlimeComponent>(slime).ExtractsProduced;
            var damage = new DamageSpecifier { DamageDict = { { "Blunt", 200 } } };
            entities.System<DamageableSystem>().TryChangeDamage(slime, damage, true);

            Assert.That(entities.System<Content.Shared.Mobs.Systems.MobStateSystem>().IsDead(slime), Is.True, "The slime is dead.");
            var ev = new ClimbedOnEvent(slime, slime);
            entities.EventBus.RaiseLocalEvent(grinder, ref ev);
            Assert.That(entities.IsQueuedForDeletion(slime) || entities.Deleted(slime), Is.True, "The grinder takes the slime.");
        });

        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            var extracts = entities.EntityQuery<SlimeExtractComponent>()
                .Count(e => entities.GetComponent<MetaDataComponent>(e.Uid()).EntityPrototype?.ID == "GreySlimeExtract" && OnMap(entities, e.Uid(), map.MapId));
            Assert.That(extracts, Is.EqualTo(produced), "The grinder makes the slime's extract count of its breed's extract.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 652: a slime splitting mid-meal lets go, so the half-eaten mob can be fed on again.</summary>
    [Test]
    public async Task SplittingSlimeFreesItsMeal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        EntityUid target = default;
        await server.WaitPost(() =>
        {
            var slime = SpawnGrey(entities, map.GridCoords);
            target = entities.SpawnAttachedTo("MobMonkey", map.GridCoords.Offset(new Vector2(0.5f, 0)));
            var comp = entities.GetComponent<SlimeComponent>(slime);
            entities.System<SlimeLatchSystem>().Latch((slime, comp), target);
            entities.System<XenobiologySystem>().DoMitosis((slime, comp));
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<BeingLatchedComponent>(target), Is.False, "The monkey is still marked as being eaten.");
            Assert.That(entities.HasComponent<SlimeDamageOvertimeComponent>(target), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LatchedSlimesFeedOnTheirTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        EntityUid slime = default, target = default;
        var startHunger = 0f;
        await server.WaitPost(() =>
        {
            slime = SpawnGrey(entities, map.GridCoords);
            target = entities.SpawnAttachedTo("MobMonkey", map.GridCoords.Offset(new Vector2(0.5f, 0)));
            entities.System<SlimeLatchSystem>().Latch((slime, entities.GetComponent<SlimeComponent>(slime)), target);
            startHunger = entities.System<HungerSystem>().GetHunger(entities.GetComponent<HungerComponent>(slime));
        });

        await server.WaitRunTicks(120);
        await server.WaitAssertion(() =>
        {
            var hunger = entities.System<HungerSystem>().GetHunger(entities.GetComponent<HungerComponent>(slime));
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<DamageableComponent>(target).TotalDamage, Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(hunger, Is.GreaterThan(startHunger), "Feeding fills the slime.");
                Assert.That(entities.GetComponent<TransformComponent>(slime).ParentUid, Is.EqualTo(target));
            });

            var comp = entities.GetComponent<SlimeComponent>(slime);
            entities.System<SlimeLatchSystem>().Unlatch((slime, comp));
            Assert.That(comp.LatchedTarget, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Steroid and boost jelly are capped on the slime that is dosed and stop there, so a line can't snowball.</summary>
    [Test]
    public async Task JellyBonusIsCappedAndNotInherited()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        EntityUid slime = default;
        int extracts = 0, offspring = 0;
        await server.WaitPost(() =>
        {
            slime = SpawnGrey(entities, map.GridCoords);
            var comp = entities.GetComponent<SlimeComponent>(slime);
            extracts = comp.ExtractsProduced;
            offspring = comp.MaxOffspring;

            // Twice the dose the caps allow.
            var jelly = new Solution("XenobioJellyPurple", FixedPoint2.New(XenobiologySystem.MaxJellyExtracts * 2));
            jelly.AddReagent("XenobioJellyCerulean", FixedPoint2.New(XenobiologySystem.MaxJellyOffspring));
            Assert.That(entities.System<BloodstreamSystem>().TryAddToChemicals(slime, jelly), Is.True);
        });

        await server.WaitRunTicks(450);
        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<SlimeComponent>(slime);
            Assert.Multiple(() =>
            {
                Assert.That(comp.ExtractsProduced, Is.EqualTo(extracts + XenobiologySystem.MaxJellyExtracts),
                    "Steroid jelly adds extracts up to its cap.");
                Assert.That(comp.MaxOffspring, Is.EqualTo(offspring + XenobiologySystem.MaxJellyOffspring),
                    "Boost jelly adds offspring up to its cap.");
            });

            entities.System<XenobiologySystem>().DoMitosis((slime, comp));
            var children = entities.EntityQuery<SlimeComponent>().Where(s => s.Uid() != slime && OnMap(entities, s.Uid(), map.MapId)).ToList();
            Assert.That(children, Is.Not.Empty);
            foreach (var child in children)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(child.ExtractsProduced, Is.EqualTo(extracts), "Offspring don't inherit the steroid bonus.");
                    Assert.That(child.MaxOffspring, Is.EqualTo(offspring), "Offspring don't inherit the boost bonus.");
                });
                entities.DeleteEntity(child.Uid());
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WolfgateVendorSellsLiveGreySlimes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var stock = protos.Index<Content.Shared.VendingMachines.VendingMachineInventoryPrototype>(WGWolfgateVendInventoryProto);
            Assert.That(stock.StartingInventory.ContainsKey("MobSlimeXenobioBabyGrey"), Is.True);

            // A vendor spawns the stocked prototype next to itself; that has to leave a live grey slime.
            var slime = SpawnGrey(entities, map.GridCoords);
            Assert.That(entities.GetComponent<SlimeComponent>(slime).Breed.Id, Is.EqualTo("GreyMutation"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StarterCrateHoldsItsSlimes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        EntityUid crate = default;
        await server.WaitPost(() => crate = entities.SpawnAttachedTo("WGCrateXenobiologyStarter", map.GridCoords));
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            var containers = entities.System<Robust.Shared.Containers.SharedContainerSystem>();
            var slimes = entities.EntityQuery<SlimeComponent>().Select(s => s.Uid()).Where(s => OnMap(entities, s, map.MapId)).ToList();
            Assert.That(slimes, Has.Count.EqualTo(2));
            Assert.That(slimes.All(s => containers.TryGetContainingContainer((s, null), out var c) && c.Owner == crate), Is.True,
                "The starter slimes stay in the crate until it is opened.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>One board per research server: a second console adds no bounties, and a skip swaps only the one skipped.</summary>
    [Test]
    public async Task BountyBoardIsSharedByAServersConsoles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        await server.WaitAssertion(() =>
        {
            entities.SpawnAttachedTo("ResearchAndDevelopmentServer", map.GridCoords);
            var first = entities.SpawnAttachedTo("ComputerScienceXenobiologyBounty", map.GridCoords);
            var second = entities.SpawnAttachedTo("ComputerScienceXenobiologyBounty", map.GridCoords);
            var system = entities.System<XenobiologyBountyConsoleSystem>();

            Assert.That(system.TryGetBoard(first, out _, out var board), Is.True, "A console links to its grid's research server.");
            Assert.That(system.TryGetBoard(second, out _, out var other), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(other, Is.SameAs(board), "Both consoles show the server's one board.");
                Assert.That(board!.Bounties, Has.Count.EqualTo(board.BoardSize));
                Assert.That(board.Bounties.Select(b => b.Bounty).Distinct().Count(), Is.EqualTo(board.BoardSize));
            });

            var skipped = board!.Bounties[0];
            var kept = board.Bounties.Skip(1).Select(b => b.Id).ToList();
            Assert.That(system.TrySkip(board, skipped.Id, first), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(board.Bounties, Has.Count.EqualTo(board.BoardSize), "A skip swaps the bounty for another.");
                Assert.That(board.Bounties.Select(b => b.Bounty), Does.Not.Contain(skipped.Bounty));
                Assert.That(kept.All(id => board.Bounties.Any(b => b.Id == id)), Is.True, "A skip leaves the other bounties alone.");
                Assert.That(system.TrySkip(board, board.Bounties[0].Id, first), Is.False, "Skipping has a cooldown.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A spent extract isn't worth points, and a bounty handed in stays off the board until the next refresh.</summary>
    [Test]
    public async Task BountyPaysOnceForUnspentExtracts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var research = entities.SpawnAttachedTo("ResearchAndDevelopmentServer", map.GridCoords);
            var console = entities.SpawnAttachedTo("ComputerScienceXenobiologyBounty", map.GridCoords);
            var system = entities.System<XenobiologyBountyConsoleSystem>();
            var any = protos.Index(BountyExtractAnyThreeProto);
            Assert.That(system.TryGetBoard(console, out _, out var board), Is.True);
            board!.Bounties.Clear();
            board.Bounties.Add(new XenobiologyBountyData(any, 1));
            var id = board.Bounties[0].Id;

            var bag = entities.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
            var storage = entities.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            var extracts = new List<EntityUid>();
            for (var i = 0; i < 3; i++)
            {
                extracts.Add(entities.SpawnAttachedTo("GreySlimeExtract", map.GridCoords));
                storage.Insert(bag, extracts[i], out _, playSound: false);
            }

            Assert.That(system.IsBountyComplete(bag, any.Entries, out var handedIn), Is.True);
            Assert.That(handedIn, Has.Count.EqualTo(3));

            var points = entities.GetComponent<Content.Shared.Research.Components.ResearchServerComponent>(research);
            var before = points.Points;
            var spent = entities.GetComponent<SlimeExtractComponent>(extracts[0]);
            spent.Spent = true;
            entities.EventBus.RaiseLocalEvent(console, new XenobiologyBountyFulfillMessage(id) { Actor = bag });
            Assert.Multiple(() =>
            {
                Assert.That(system.IsBountyComplete(bag, any.Entries, out _), Is.False, "A spent extract doesn't count.");
                Assert.That(points.Points, Is.EqualTo(before));
                Assert.That(board.Bounties, Has.Count.EqualTo(1));
            });

            spent.Spent = false;
            entities.EventBus.RaiseLocalEvent(console, new XenobiologyBountyFulfillMessage(id) { Actor = bag });
            Assert.Multiple(() =>
            {
                Assert.That(points.Points, Is.EqualTo(before + (int) any.PointsAwarded));
                Assert.That(board.Bounties, Is.Empty, "A bounty handed in isn't replaced before the refresh.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
