#nullable enable
using System.IO;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.RaceGoblin.Kitbash;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Materials;
using Content.Shared.Prying.Components;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceGoblin;

/// <summary>Two tools lashed into one do one job at a time, a little slower, and come apart as they went in.</summary>
[TestFixture]
[TestOf(typeof(WGLashedToolSystem))]
public sealed class LashedToolTest
{
    private const string Lashed = "WGLashedTool";

    [Test]
    public async Task LashedTurnedAndTakenApart()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);
        var kitbash = server.System<WGKitbashSystem>();
        var tools = server.System<SharedToolSystem>();
        var hands = server.System<SharedHandsSystem>();

        Entity<WGKitbasherComponent> goblin = default;
        EntityUid screwdriver = default, crowbar = default, tool = default;
        await server.WaitAssertion(() =>
        {
            var body = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 1, 1);
            goblin = (body, entMan.GetComponent<WGKitbasherComponent>(body));
            screwdriver = GoblinTestKit.Give(entMan, map, goblin, "Screwdriver");
            crowbar = GoblinTestKit.Place(entMan, map, "Crowbar", 1, 1);
            Assert.That(kitbash.TryStartLashing(goblin, screwdriver, crowbar), Is.False, "it holds without anything to tie it");

            GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            foreach (var barred in new[] { "Welder", "JawsOfLife", "PowerDrill", "Multitool", "Screwdriver", Lashed, "KitchenKnife" })
            {
                Assert.That(kitbash.TryStartLashing(goblin, screwdriver, GoblinTestKit.Place(entMan, map, barred, 1, 1)), Is.False, barred);
            }

            Assert.That(kitbash.TryStartLashing(goblin, screwdriver, crowbar), Is.True);
        });
        await pair.RunSeconds(7);

        await server.WaitAssertion(() =>
        {
            tool = hands.EnumerateHeld(goblin).Single(held => entMan.HasComponent<WGLashedToolComponent>(held));
            Assert.That(entMan.GetComponent<MetaDataComponent>(tool).EntityName, Is.EqualTo("screwbar"));
            Assert.That(entMan.HasComponent<TagComponent>(tool), Is.False, "it passes for one of its tools on a whitelist");

            Assert.That(tools.HasQuality(tool, "Screwing"), Is.True);
            Assert.That(tools.HasQuality(tool, "Prying"), Is.False, "it does both jobs at once");
            Assert.That(entMan.GetComponent<PryingComponent>(tool).Enabled, Is.False);
            Assert.That(entMan.GetComponent<ToolComponent>(tool).SpeedModifier, Is.LessThan(1f).And.GreaterThanOrEqualTo(0.8f));

            var pricing = server.System<PricingSystem>();
            Assert.That(pricing.GetPrice(tool), Is.LessThanOrEqualTo(pricing.GetPrice(screwdriver) + pricing.GetPrice(crowbar) + 1));

            server.System<WGLashedToolSystem>().Turn((tool, entMan.GetComponent<WGLashedToolComponent>(tool)));
            Assert.That(tools.HasQuality(tool, "Prying"), Is.True);
            Assert.That(tools.HasQuality(tool, "Screwing"), Is.False);
            var prying = entMan.GetComponent<PryingComponent>(tool);
            Assert.That(prying.Enabled, Is.True);
            Assert.That(prying.SpeedModifier, Is.LessThan(1f), "it pries as fast as the real one");
            Assert.That(prying.PryPowered || prying.Force, Is.False, "it opens what a crowbar can't");

            Assert.That(kitbash.TryStartApart(tool, goblin), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(tool), Is.True);
            Assert.That(entMan.Deleted(screwdriver) || entMan.Deleted(crowbar), Is.False, "a tool was lost");
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(screwdriver), Is.True, "the first tool isn't back in hand");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RiggedHalfWearsAndBreaksTheLashing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);

        EntityUid tool = default, rigged = default, wrench = default;
        await server.WaitAssertion(() =>
        {
            var body = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 1, 1);
            (tool, rigged, wrench) = Tie(entMan, new EntityCoordinates(map.Grid.Owner, 1.5f, 1.5f), "WGRiggedScrewdriver", "Wrench");
            var wear = entMan.GetComponent<WGRiggedToolComponent>(rigged);

            GoblinTestKit.Work(entMan, body, tool);
            Assert.That(wear.Uses, Is.EqualTo(4), "lashing saves a rigged tool from wear");

            // The other end can work as long as it likes.
            var lashed = (tool, entMan.GetComponent<WGLashedToolComponent>(tool));
            server.System<WGLashedToolSystem>().Turn(lashed);
            GoblinTestKit.Work(entMan, body, tool);
            Assert.That(wear.Uses, Is.EqualTo(4));

            server.System<WGLashedToolSystem>().Turn(lashed);
            for (var i = 0; i < 4; i++)
            {
                GoblinTestKit.Work(entMan, body, tool);
            }
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(tool) && entMan.Deleted(rigged), Is.True, "it outlived its rigged half");
            Assert.That(entMan.Deleted(wrench), Is.False, "the good half was lost");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ComesThroughAShipSave()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var shipyard = server.System<ShipyardSystem>();

        string? data = null;
        await server.WaitAssertion(() =>
        {
            var ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(100f, 100f));
            DrydockTest.SetFloor(pair, ship, 5);
            var (tool, rigged, _) = Tie(entMan, new EntityCoordinates(ship, 2.5f, 2.5f), "WGRiggedCrowbar", "Wirecutter");
            entMan.GetComponent<WGRiggedToolComponent>(rigged).Uses = 2;
            server.System<WGLashedToolSystem>().Turn((tool, entMan.GetComponent<WGLashedToolComponent>(tool)));
            Assert.That(shipyard.TrySaveShip(ship, out data), Is.True, "The ship should save.");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True, "The ship should load.");
            EntityUid copy = default;
            var query = entMan.EntityQueryEnumerator<WGLashedToolComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == loaded)
                    copy = uid;
            }

            Assert.That(copy.Valid, Is.True, "The lashed tool should come back with the ship.");
            var tools = server.System<SharedToolSystem>();
            Assert.That(tools.HasQuality(copy, "Cutting"), Is.True, "it came back turned the other way");

            var lashed = server.System<WGLashedToolSystem>();
            Entity<WGLashedToolComponent> tool = (copy, entMan.GetComponent<WGLashedToolComponent>(copy));
            lashed.Turn(tool);
            Assert.That(tools.HasQuality(copy, "Prying"), Is.True);
            Assert.That(entMan.GetComponent<WGRiggedToolComponent>(lashed.Pointing(tool)!.Value).Uses, Is.EqualTo(2), "the save mended a worn tool");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StoredAndRecycledWhole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);
        var loader = server.System<MapLoaderSystem>();
        var lashed = server.System<WGLashedToolSystem>();
        var here = new EntityCoordinates(map.Grid.Owner, 1.5f, 1.5f);

        await server.WaitAssertion(() =>
        {
            // The way a safety deposit box keeps an item.
            var (tool, rigged, _) = Tie(entMan, here, "WGRiggedCrowbar", "Wrench");
            var wear = entMan.GetComponent<WGRiggedToolComponent>(rigged);
            wear.Uses = 3;
            wear.FallsApartAt = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(4);
            using var writer = new StringWriter();
            Assert.That(loader.TrySaveEntity(tool, writer), Is.True);
            using var reader = new StringReader(writer.ToString());
            Assert.That(loader.TryLoadEntity(reader, "test", out var loaded), Is.True);

            Entity<WGLashedToolComponent> copy = (loaded!.Value.Owner, entMan.GetComponent<WGLashedToolComponent>(loaded.Value.Owner));
            Assert.That(server.System<SharedToolSystem>().HasQuality(copy, "Prying"), Is.True);
            Assert.That(lashed.Pointing(copy, true), Is.Not.Null, "a tool was lost in the box");
            var kept = entMan.GetComponent<WGRiggedToolComponent>(lashed.Pointing(copy)!.Value);
            Assert.That(kept.Uses, Is.EqualTo(3));
            Assert.That((kept.FallsApartAt - server.ResolveDependency<IGameTiming>().CurTime).TotalMinutes, Is.EqualTo(4).Within(0.2));
            entMan.DeleteEntity(copy);

            var (chewed, first, second) = Tie(entMan, here, "Crowbar", "Wrench");
            var reclaimed = new GotReclaimedEvent(here);
            entMan.EventBus.RaiseLocalEvent(chewed, ref reclaimed);
            entMan.DeleteEntity(chewed);
            Assert.That(entMan.Deleted(first) || entMan.Deleted(second), Is.False, "a recycler ate a tool with the lashing");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShowsBothTools()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        EntityUid tool = default;

        await client.WaitAssertion(() =>
        {
            (tool, _, _) = Tie(client.EntMan, null, "Wirecutter", "Wrench");
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(tool).AllLayers.Count(), Is.EqualTo(1));
        });
        await pair.RunTicksSync(3);

        await client.WaitAssertion(() =>
        {
            // Two layers of the wirecutter and one of the wrench.
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(tool).AllLayers.Count(), Is.EqualTo(3), "it doesn't show both tools");
            client.EntMan.DeleteEntity(tool);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Two tools already tied together.</summary>
    private static (EntityUid Tool, EntityUid First, EntityUid Second) Tie(IEntityManager entMan, EntityCoordinates? at, string first, string second)
    {
        var containers = entMan.System<SharedContainerSystem>();
        var tool = Spawn(Lashed);
        var a = Spawn(first);
        var b = Spawn(second);
        Assert.That(containers.Insert(a, containers.EnsureContainer<ContainerSlot>(tool, WGLashedToolComponent.FirstSlot)), Is.True);
        Assert.That(containers.Insert(b, containers.EnsureContainer<ContainerSlot>(tool, WGLashedToolComponent.SecondSlot)), Is.True);
        return (tool, a, b);

        EntityUid Spawn(string prototype)
        {
            return at is { } here ? entMan.SpawnAttachedTo(prototype, here) : entMan.Spawn(prototype, MapCoordinates.Nullspace);
        }
    }
}
