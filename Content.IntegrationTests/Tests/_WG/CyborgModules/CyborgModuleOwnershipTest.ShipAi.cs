#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.Shipyard;
using Content.Server.Cargo.Systems;
using Content.Server.Silicons.Borgs;
using Content.Shared._WG.CyborgModules;
using Content.Shared._WG.ShipAi;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CyborgModules;

/// <summary>The modules of a player who starts as a ship's AI: in the ship's cyborg, once a shift, by the same rules.</summary>
public sealed partial class CyborgModuleOwnershipTest
{
    private const string ShipCyborg = "WGBorgAiShip";
    private const string ShipCyborgTsf = "WGBorgAiShipTSF";

    /// <summary>What an AI's cyborg can become is what the page shows, so one selection serves both lives.</summary>
    [Test]
    public async Task PageShowsShipCyborgTypesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var types = WGCyborgModuleRules.Types(server.ProtoMan, server.EntMan.ComponentFactory).Select(type => type.ID).ToList();
            foreach (var chassis in new[] { ShipCyborg, ShipCyborgTsf })
            {
                Assert.That(server.ProtoMan.Index<EntityPrototype>(chassis).TryComp<BorgSwitchableTypeComponent>(out var switchable, server.EntMan.ComponentFactory));
                Assert.That(switchable!.TypeWhitelist.Select(type => type.Id), Is.SubsetOf(types));
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipAiTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var mobState = entMan.System<MobStateSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var pricing = entMan.System<PricingSystem>();
        var both = new[] { Cable, Surgery };

        // In its core at the end, its cyborg whole: both are kept. In the cyborg they add nothing to the ship's price, and
        // the ship's own munitions module still has its slot.
        var ai = await SpawnShipAi(pair, bench);
        await server.WaitAssertion(() =>
        {
            Assert.That(ai.Modules.Keys, Is.EquivalentTo(both), "The AI's modules didn't go into its ship's cyborg.");
            Assert.That(bench.Inside(ai.Borg), Does.Contain("WGBorgModuleMunitions").And.Not.Contain("BorgModuleSurgery"));
            var borgs = entMan.System<BorgSystem>();
            foreach (var module in ai.Modules.Values)
            {
                borgs.UnselectModule(ai.Borg);
                borgs.SelectModule(ai.Borg, module);
            }

            Assert.That(pricing.GetPrice(ai.Borg), Is.LessThanOrEqualTo(2100), "Bought modules raise what the ship sells for.");
            borgs.UnselectModule(ai.Borg);
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ai.Borg);
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EquivalentTo(both), "An AI in its core lost the modules of its whole cyborg.");
        await bench.Clean(ai.Borg, ai.Core);

        // The core destroyed under it, the cyborg whole: kept.
        ai = await SpawnShipAi(pair, bench);
        await server.WaitPost(() =>
        {
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ai.Borg);
            minds.WipeMind(minds.GetOrCreateMind(bench.Owner.User).Owner);
            entMan.DeleteEntity(ai.Core);
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EquivalentTo(both), "Losing the core cost the modules of a whole cyborg.");
        await bench.Clean(ai.Borg);

        // Somebody else in the cyborg at the end: gone.
        ai = await SpawnShipAi(pair, bench);
        await server.WaitPost(() =>
        {
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ai.Borg);
            minds.TransferTo(minds.CreateMind(null).Owner, ai.Borg);
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.Empty, "The modules of a cyborg in someone else's hands were kept.");
        await bench.Clean(ai.Borg, ai.Core);

        // The cyborg dead, its AI alive in the core: gone.
        ai = await SpawnShipAi(pair, bench);
        await server.WaitPost(() =>
        {
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ai.Borg);
            mobState.ChangeMobState(ai.Borg, MobState.Dead);
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.Empty, "The modules of a dead cyborg were kept.");
        await bench.Clean(ai.Borg, ai.Core);

        // Taken out and left aboard: worth half its price as loot, and gone. The other stays.
        ai = await SpawnShipAi(pair, bench);
        await server.WaitAssertion(() =>
        {
            containers.TryRemoveFromContainer(ai.Modules[Cable], force: true);
            Assert.That(pricing.GetPrice(ai.Modules[Cable]), Is.EqualTo(12500).Within(1));
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Surgery }));
        await bench.Clean(ai.Borg, ai.Core, ai.Modules[Cable]);

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship sold with its AI's cyborg aboard pays nothing for the modules in it and takes none of them. They are no loot
    /// while the hull still stands, and can be sold in the creator. A dead cyborg's modules are lost all the same.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ShipSoldTest(bool dead)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var ai = await SpawnShipAi(pair, bench);

        await server.WaitAssertion(() =>
        {
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ai.Borg);
            // Its player leaves with the money before the hull goes.
            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(minds.GetOrCreateMind(bench.Owner.User).Owner);
            if (dead)
                entMan.System<MobStateSystem>().ChangeMobState(ai.Borg, MobState.Dead);

            var sold = new ShipSoldEvent(bench.Grid, ai.Core, bench.Grid, 0);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sold);
            if (dead)
                return;

            var cable = ai.Modules[Cable];
            var pricing = entMan.System<PricingSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer((cable, null, null), out var seat));
            containers.TryRemoveFromContainer(cable, force: true);
            Assert.That(pricing.GetPrice(cable), Is.LessThan(1000), "A module kept through a sale is loot in the sold hull.");
            containers.Insert(cable, seat!, force: true);
        });
        await bench.Clean(ai.Borg, ai.Core);

        if (!dead)
        {
            // Sold here instead of kept, it pays half once.
            await bench.Send(bench.Stored().WithCyborgModuleDraft([Surgery], [], [Cable]));
            Assert.That(bench.Stored().BankBalance, Is.EqualTo(12500));
        }

        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(dead ? Array.Empty<ProtoId<WGCyborgModulePrototype>>() : new[] { Surgery }));

        await pair.CleanReturnAsync();
    }

    /// <summary>One set a shift: an AI gets none on a second ship or as a cyborg, and a cyborg none as an AI.</summary>
    [Test]
    public async Task OneSetAShiftTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        var first = await SpawnShipAi(pair, bench);
        Assert.That(first.Modules, Has.Count.EqualTo(2));
        await server.WaitPost(() => entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(first.Borg));

        var second = await SpawnShipAi(pair, bench);
        Assert.That(second.Modules, Is.Empty, "An AI got a second set on another ship.");
        await server.WaitPost(() => entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(second.Borg));

        EntityUid cyborg = default;
        await server.WaitAssertion(() =>
        {
            cyborg = entMan.SpawnAttachedTo(Chassis, bench.Coords);
            bench.Modules.Track(cyborg, bench.Owner);
            PickMedical(entMan, cyborg);
            Assert.That(bench.Modules.FittedNow(cyborg).All(entry => entry.Owner == null), "An AI got a second set as a cyborg.");
            Assert.That(bench.Modules.FittedNow(first.Borg).Count(entry => entry.Owner == bench.Owner), Is.EqualTo(2), "The first set is gone.");
        });

        // The set is still in the first ship's cyborg at the end.
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EquivalentTo(new[] { Cable, Surgery }));
        await bench.Clean(first.Borg, first.Core, second.Borg, second.Core, cyborg);

        var (borg, _) = await bench.Spawn();
        var after = await SpawnShipAi(pair, bench);
        Assert.That(after.Modules, Is.Empty, "A cyborg got a second set as a ship's AI.");
        await bench.Clean(borg, after.Borg, after.Core);

        await pair.CleanReturnAsync();
    }

    /// <summary>A ghost who takes a core gets nothing, nor does a cyborg an AI links besides its ship's.</summary>
    [Test]
    public async Task OnlyTheShipsCyborgTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);

        var ghost = await SpawnShipAi(pair, bench, job: false);
        Assert.That(ghost.Modules, Is.Empty, "A ghost in a core got its character's modules.");
        await pair.Server.WaitPost(() => pair.Server.EntMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(ghost.Borg));
        await bench.Clean(ghost.Borg, ghost.Core);

        var linked = await SpawnShipAi(pair, bench, chassis: Chassis);
        Assert.That(linked.Modules, Is.Empty, "A cyborg the AI linked itself got the modules.");
        await bench.Clean(linked.Borg, linked.Core);

        await pair.CleanReturnAsync();
    }

    /// <summary>Starts the bench's character as the AI in a core, which takes a cyborg over and picks the medical type for it.</summary>
    /// <param name="job">Whether it started there through the Ship AI job.</param>
    private static async Task<(EntityUid Core, EntityUid Borg, Dictionary<ProtoId<WGCyborgModulePrototype>, EntityUid> Modules)> SpawnShipAi(
        IntegrationTests.Pair.TestPair pair, Bench bench, bool job = true, string chassis = ShipCyborg)
    {
        await bench.Set(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(0).WithCyborgModules([Cable, Surgery], [Cable, Surgery], []));
        var entMan = pair.Server.EntMan;
        EntityUid core = default, brain = default, borg = default;
        await pair.Server.WaitAssertion(() =>
        {
            // On tiles of their own, or they push each other off the grid and out of the AI's reach.
            var grid = entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(bench.Grid);
            var maps = entMan.System<SharedMapSystem>();
            var tile = maps.GetTileRef(bench.Grid, grid, bench.Coords).Tile;
            for (var x = -1; x < 6; x++)
            {
                for (var y = -2; y < 3; y++)
                    maps.SetTile(bench.Grid, grid, new Vector2i(x, y), tile);
            }

            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(bench.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<WGAiDeedSystem>().TryGetCore(brain, out core));
            borg = entMan.SpawnAttachedTo(chassis, new EntityCoordinates(bench.Grid, 3.5f, 0.5f));
            entMan.EnsureComponent<Content.Shared._CorvaxNext.Silicons.Borgs.Components.AiRemoteControllerComponent>(borg);
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(bench.Owner.User).Owner, brain);
            if (job)
                bench.Modules.TrackAi(brain, bench.Owner);
        });
        await pair.RunTicksSync(5);
        await pair.Server.WaitPost(() => entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg));
        await pair.RunTicksSync(5);

        var modules = new Dictionary<ProtoId<WGCyborgModulePrototype>, EntityUid>();
        await pair.Server.WaitAssertion(() =>
        {
            PickMedical(entMan, borg);
            foreach (var (module, bought, _) in bench.Modules.FittedNow(borg))
            {
                if (bought is { } id)
                    modules[id] = module;
            }
        });
        return (core, borg, modules);
    }

    private static void PickMedical(IEntityManager entMan, EntityUid borg)
    {
        entMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage("medical", "default_medical")
        {
            Actor = borg,
            UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
        });
        Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(borg).SelectedBorgType?.Id, Is.EqualTo("medical"));
    }
}
