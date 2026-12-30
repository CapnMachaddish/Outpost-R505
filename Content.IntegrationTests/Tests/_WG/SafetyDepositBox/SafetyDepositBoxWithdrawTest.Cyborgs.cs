#nullable enable
using System.Linq;
using Content.Server.Silicons.Borgs;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>A cyborg stores a module of its own in a box and takes it out again, with nothing but its gripper hands.</summary>
public sealed partial class SafetyDepositBoxWithdrawTest
{
    private const string SmallBox = "SafetyDepositBoxSmall";
    private const string GripperModule = "WGBorgModuleGripper";
    private const string SpareCell = "PowerCellMedium";

    [TestCase(SmallBox)]
    [TestCase(RealBox)]
    public async Task CyborgStoresItsModuleInABox(string boxProto)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = bench.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var slots = entMan.System<ItemSlotsSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var placeholders = entMan.System<HandPlaceholderSystem>();
        var console = entMan.GetComponent<SafetyDepositConsoleComponent>(bench.Console);

        var boxId = await bench.PrepareBox(Array.Empty<string>(), boxProto: boxProto);
        var box = (await bench.BoxesInWorld(boxId)).Single();
        var borg = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            Assert.That(minds.TryGetMind(bench.Body, out var mind, out _), "The player has no mind.");
            borg = SpawnModuleBorg(bench);
            minds.TransferTo(mind, borg);
            bench.Body = borg;
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var gripper = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
                .Single(module => ModuleProto(entMan, module) == GripperModule);
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, gripper);
            EmptyLooseHands(entMan, borg);

            Assert.That(slots.TryEjectToHands(bench.Console, console.BoxSlot, borg), "The box doesn't come out of the console.");
            Assert.That(hands.IsHolding(borg, box), "The ejected box didn't go in a gripper hand.");
            Assert.That(hands.TryDrop(borg, box), "The cyborg can't put the box down.");
            Assert.That(containers.IsEntityInContainer(box), Is.False, "The box isn't on the floor.");
            ClickWithEmptyHands(entMan, borg, box);
            Assert.That(hands.IsHolding(borg, box), "No gripper hand takes the box from the floor.");

            var module = InstalledModule(bench, borg);
            entMan.EventBus.RaiseLocalEvent(borg, new BorgRemoveModuleBuiMessage(entMan.GetNetEntity(module)) { Actor = borg });
            Assert.That(hands.IsHolding(borg, module), "The cyborg's own module didn't go in a gripper hand.");

            var stored = entMan.GetComponent<StorageComponent>(box).Container;
            UseHeld(entMan, borg, module, box);
            Assert.That(stored.Contains(module), "The module didn't go in the box.");

            Assert.That(hands.IsHolding(borg, box, out var boxHand), "The cyborg let go of the box.");
            hands.SetActiveHand(borg, boxHand);
            Assert.That(placeholders.WgTakeStored(borg, box, module, out var taken) && taken, "The module doesn't come out of the box.");
            Assert.That(hands.IsHolding(borg, module), "The module isn't in a gripper hand.");
            UseHeld(entMan, borg, module, box);
            Assert.That(stored.Contains(module), "The module didn't go back in the box.");

            UseHeld(entMan, borg, box, bench.Console);
            Assert.That(console.BoxSlot.Item, Is.EqualTo(box), "The console didn't take the box from a gripper hand.");
        });

        await bench.Send(new SafetyDepositDepositMessage());
        Assert.That((await bench.Db.GetSafetyDepositBox(boxId))!.Items, Has.Count.EqualTo(1), "The module wasn't stored.");
        Assert.That(await bench.BoxesInWorld(boxId), Is.Empty, "The stored box is still in the world.");

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        box = (await bench.BoxesInWorld(boxId)).Single();
        Assert.That(await bench.StoredItems(StoredModule), Has.Count.EqualTo(1), "The module didn't come out exactly once.");
        await server.WaitAssertion(() =>
        {
            Assert.That(hands.IsHolding(borg, box), "The withdrawn box didn't go in a gripper hand.");
            Assert.That(entMan.GetComponent<StorageComponent>(box).Container.ContainedEntities.Select(item => ModuleProto(entMan, item)),
                Is.EqualTo(new[] { StoredModule }), "The withdrawn box doesn't hold the module.");
            UseHeld(entMan, borg, box, bench.Console);

            // With both loose hands full the box still leaves the slot.
            for (var i = 0; i < 2; i++)
                ClickWithEmptyHands(entMan, borg, entMan.SpawnAttachedTo(SpareCell, bench.Coords));
            Assert.That(slots.TryEjectToHands(bench.Console, console.BoxSlot, borg), "The box is stuck in the console.");
            Assert.That(containers.IsEntityInContainer(box), Is.False, "The box isn't on the floor beside the console.");
        });

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>Puts down what the gripper hands start with, except the ID card and the sheets.</summary>
    private static void EmptyLooseHands(IEntityManager entMan, EntityUid borg)
    {
        var hands = entMan.System<SharedHandsSystem>();
        foreach (var held in hands.EnumerateHeld(borg).Where(e => ModuleProto(entMan, e) is "PowerCellSmallPrinted" or "JerryCan").ToArray())
            Assert.That(hands.TryDrop(borg, held), "The cyborg can't empty a loose hand.");
    }

    private static void ClickWithEmptyHands(IEntityManager entMan, EntityUid borg, EntityUid target)
    {
        var interaction = entMan.System<SharedInteractionSystem>();
        var coords = entMan.GetComponent<TransformComponent>(target).Coordinates;
        foreach (var hand in entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Where(entMan.HasComponent<HandPlaceholderComponent>).ToArray())
            interaction.RangedInteractDoBefore(borg, hand, target, coords, canReach: true);
    }

    /// <summary>Clicks something with an item the cyborg holds, with that hand active.</summary>
    private static void UseHeld(IEntityManager entMan, EntityUid borg, EntityUid item, EntityUid target)
    {
        var hands = entMan.System<SharedHandsSystem>();
        Assert.That(hands.IsHolding(borg, item, out var hand), "The cyborg doesn't hold what it should use.");
        hands.SetActiveHand(borg, hand);
        entMan.System<SharedInteractionSystem>().InteractUsing(borg, item, target,
            entMan.GetComponent<TransformComponent>(target).Coordinates, checkCanInteract: false, checkCanUse: false);
    }
}
