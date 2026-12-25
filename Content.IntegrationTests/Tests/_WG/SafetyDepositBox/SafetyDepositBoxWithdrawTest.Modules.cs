#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.GameTicking;
using Content.Server.Silicons.Borgs;
using Content.Server.Stack;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>A cyborg module in a real box: nothing is copied or filled up again on the way.</summary>
public sealed partial class SafetyDepositBoxWithdrawTest
{
    private const string RealBox = "SafetyDepositBoxLarge";
    private const string ModuleBorg = "BorgChassisEngineer";
    private const string StoredModule = "BorgModuleConstruction";
    private const string ModuleBag = "ConstructionBag";
    private const string Steel = "WGSheetSteelBorg";
    private const string Plasteel = "WGSheetPlasteelBorg";

    /// <summary>
    /// A used module comes out with its stacks as low as they were and the hand it was emptied from still empty, in the same
    /// round and in the next, and stays so when a cyborg takes it.
    /// </summary>
    [TestCase(false, TestName = "AUsedModuleGainsNothingInARound")]
    [TestCase(true, TestName = "AUsedModuleGainsNothingInTheNextRound")]
    public async Task UsedModuleGainsNothing(bool nextRound)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = !nextRound });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = bench.EntMan;
        var stored = new List<string>();

        var boxId = await bench.DepositBox(new[] { StoredModule }, boxProto: RealBox, fill: (box, storage) =>
        {
            var borg = SpawnModuleBorg(bench);
            var module = InstalledModule(bench, borg);
            var borgs = entMan.System<BorgSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, module);

            var held = hands.EnumerateHeld(borg).ToArray();
            entMan.System<StackSystem>().SetCount(held.Single(e => ModuleProto(entMan, e) == Steel), 3);
            entMan.System<StackSystem>().SetCount(held.Single(e => ModuleProto(entMan, e) == Plasteel), 2);
            Assert.That(hands.TryDrop(borg, held.Single(e => ModuleProto(entMan, e) == ModuleBag)), "The cyborg can't put the bag down.");

            TakeOutModule(bench, borg, module);
            stored = ModuleItems(entMan, module);
            Assert.That(stored, Does.Contain($"{Steel} 3").And.Contain($"{Plasteel} 2"), "Precondition: the module is part used.");
            Assert.That(storage.Insert(box, module, out _, playSound: false), "The box refuses a used module.");
            entMan.DeleteEntity(borg);
        });

        if (nextRound)
        {
            await server.WaitPost(() => entMan.System<GameTicker>().RestartRound());
            await pair.RunTicksSync(10);
            bench = await Bench.Create(pair);
        }

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        var modules = await bench.StoredItems(StoredModule);
        Assert.That(modules, Has.Count.EqualTo(1), "The module didn't come out exactly once.");
        Assert.That((await bench.Db.GetSafetyDepositBox(boxId))!.Items, Is.Empty, "The module is still stored as well.");

        await server.WaitAssertion(() =>
        {
            var module = modules[0];
            Assert.That(ModuleItems(entMan, module), Is.EquivalentTo(stored), "The module came out holding something else.");

            var borg = SpawnModuleBorg(bench);
            var borgs = entMan.System<BorgSystem>();
            entMan.DeleteEntity(InstalledModule(bench, borg));
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(module, force: true);
            borgs.InsertModule((borg, entMan.GetComponent<BorgChassisComponent>(borg)), module);
            borgs.InstallAllModules(borg);
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, module);

            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.EnumerateHeld(borg).Count(),
                Is.EqualTo(entMan.GetComponent<ItemBorgModuleComponent>(module).Items.Count + entMan.GetComponent<DroppableBorgModuleComponent>(module).Items.Count),
                "The withdrawn module lost a hand.");

            TakeOutModule(bench, borg, module);
            Assert.That(ModuleItems(entMan, module), Is.EquivalentTo(stored), "The next cyborg got something back for free.");
            entMan.DeleteEntity(borg);
        });

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnModuleBorg(Bench bench)
    {
        var entMan = bench.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var borg = entMan.SpawnAttachedTo(ModuleBorg, bench.Coords);
        var cell = entMan.SpawnAttachedTo("PowerCellMedium", bench.Coords);
        Assert.That(containers.Insert(cell, containers.GetContainer(borg, "cell_slot"), force: true), "The cyborg did not take a power cell.");
        entMan.System<BorgSystem>().InstallAllModules(borg);
        return borg;
    }

    private static EntityUid InstalledModule(Bench bench, EntityUid borg)
    {
        return bench.EntMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
            .Single(module => ModuleProto(bench.EntMan, module) == StoredModule);
    }

    private static void TakeOutModule(Bench bench, EntityUid borg, EntityUid module)
    {
        bench.EntMan.System<BorgSystem>().UnselectModule(borg);
        Assert.That(bench.EntMan.System<SharedContainerSystem>().TryRemoveFromContainer(module), "The module doesn't come out of the cyborg.");
    }

    /// <summary>A module's tools and what is in its hands, with the size of each stack.</summary>
    private static List<string> ModuleItems(IEntityManager entMan, EntityUid module)
    {
        var containers = entMan.System<SharedContainerSystem>();
        var ids = new[] { entMan.GetComponent<ItemBorgModuleComponent>(module).ProvidedContainerId, entMan.GetComponent<DroppableBorgModuleComponent>(module).ContainerId };
        return ids.SelectMany(id => containers.GetContainer(module, id).ContainedEntities)
            .Select(item => $"{ModuleProto(entMan, item)} {(entMan.TryGetComponent<StackComponent>(item, out var stack) ? stack.Count : 1)}")
            .ToList();
    }

    private static string? ModuleProto(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
