#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Shared._WG.CyborgModules;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.SafetyDepositBox.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>What a real box refuses stays out of it inside other items too.</summary>
public sealed partial class SafetyDepositBoxWithdrawTest
{
    private const string HolsterProto = "ModsuitModuleHolster";
    private const string HolsterContainer = "mod-holster";
    private const string SuitProto = "ClothingModsuitStandard";
    private const string DuffelProto = "ClothingBackpackDuffel";
    private const string CardProto = "PassengerIDCard";
    private const string MechGun = "LightMechaSMG";
    private const string Launcher = "WeaponLauncherRocket";
    private const string AllowedGun = "WeaponPistolMk58";

    /// <summary>A refused gun keeps out what holds it, however deep, and the message names it. An allowed one doesn't.</summary>
    [TestCase(MechGun, false)]
    [TestCase(Launcher, false)]
    [TestCase(AllowedGun, true)]
    public async Task ContentsDecideWhatGoesIn(string gunProto, bool takes)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var box = entMan.SpawnAttachedTo(RealBox, map.GridCoords);
            var holster = entMan.SpawnAttachedTo(HolsterProto, map.GridCoords);
            Assert.That(storage.CanInsert(box, holster, out _), "The box refuses an empty holster module.");

            var gun = entMan.SpawnAttachedTo(gunProto, map.GridCoords);
            Assert.That(containers.Insert(gun, containers.GetContainer(holster, HolsterContainer)), $"{gunProto} doesn't go in the holster.");
            Assert.That(storage.CanInsert(box, holster, out _), Is.EqualTo(takes));

            var message = storage.WGRefusalMessage(box, holster);
            if (takes)
                Assert.That(message, Is.Null);
            else
                Assert.That(message, Does.Contain(entMan.GetComponent<MetaDataComponent>(gun).EntityName));

            var bag = entMan.SpawnAttachedTo(DuffelProto, map.GridCoords);
            Assert.That(storage.Insert(bag, holster, out _, playSound: false), "The holster module doesn't go in the duffel bag.");
            Assert.That(storage.CanInsert(box, bag, out _), Is.EqualTo(takes), "The box doesn't look into the bag.");

            // The suit itself is too big for any box, so only its contents are looked at.
            var suit = entMan.SpawnAttachedTo(SuitProto, map.GridCoords);
            Assert.That(containers.Insert(holster, entMan.GetComponent<ModSuitComponent>(suit).ModulesContainer));
            var inside = new List<EntityUid>();
            entMan.System<SafetyDepositAllowListSystem>().FindRefusedInside(
                (box, entMan.GetComponent<StorageComponent>(box), entMan.GetComponent<SafetyDepositAllowListComponent>(box)), suit, inside);
            Assert.That(inside.Contains(gun), Is.EqualTo(!takes), "The suit's modules aren't looked into.");

            foreach (var uid in new[] { suit, bag, box })
                entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A radio, or a module its cyborg started the shift with, keeps the bag it is in out of the box.</summary>
    [TestCase("ClothingHeadsetGrey", false)]
    [TestCase("RadioHandheld", false)]
    [TestCase("RadioJammer", false)]
    [TestCase("BorgModuleGPS", true)]
    public async Task RefusedItemsKeepTheirBagOut(string proto, bool module)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var box = entMan.SpawnAttachedTo(RealBox, map.GridCoords);
            var bag = entMan.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
            var item = entMan.SpawnAttachedTo(proto, map.GridCoords);
            Assert.That(storage.Insert(bag, item, out _, playSound: false), $"{proto} doesn't go in the bag.");
            if (module)
            {
                Assert.That(storage.CanInsert(box, bag, out _), "The box refuses a module nobody bought.");
                entMan.EnsureComponent<WGCyborgModulePaidComponent>(item);
            }

            Assert.That(storage.CanInsert(box, bag, out _), Is.False, $"The box takes a bag with {proto} in it.");
            entMan.DeleteEntity(bag);
            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With no free hand, what a deposit takes out lands on the floor, not in the next bag of the same box.</summary>
    [Test]
    public async Task RefusedContentsLeaveTheBoxWithFullHands()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var entMan = bench.EntMan;
        var card = EntityUid.Invalid;

        var boxId = await bench.DepositBox(new[] { DuffelProto }, boxProto: RealBox, fill: (box, storage) =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            while (hands.TryGetEmptyHand(bench.Body, out _))
                Assert.That(hands.TryPickupAnyHand(bench.Body, entMan.SpawnAttachedTo(KeptProto, bench.Coords)), "A hand stays empty.");

            var duffel = entMan.SpawnAttachedTo(DuffelProto, bench.Coords);
            Assert.That(storage.Insert(box, duffel, out _, playSound: false));
            var parent = duffel;
            foreach (var proto in new[] { "ClothingBackpack", "BoxCardboard", CardProto })
            {
                card = entMan.SpawnAttachedTo(proto, bench.Coords);
                Assert.That(containers.Insert(card, entMan.GetComponent<StorageComponent>(parent).Container, force: true));
                parent = card;
            }
        });

        var saved = await bench.Db.GetSafetyDepositBox(boxId);
        Assert.That(saved!.Items.Single().EntityData, Does.Contain("BoxCardboard").And.Not.Contain(CardProto));
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(card) && !entMan.IsQueuedForDeletion(card), "The ID card is gone.");
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(card), Is.False, "The ID card isn't on the floor.");
        });

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }

    /// <summary>A box stored with a refused gun inside an item gives both back apart, and doesn't take the gun again.</summary>
    [TestCase(MechGun)]
    [TestCase(Launcher)]
    public async Task OldContentsAreLeftAtTheBox(string gunProto)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var entMan = bench.EntMan;

        var boxId = await bench.DepositBox(new[] { KeptProto }, boxProto: RealBox);
        var data = string.Empty;
        await pair.Server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var holster = entMan.SpawnAttachedTo(HolsterProto, bench.Coords);
            Assert.That(containers.Insert(entMan.SpawnAttachedTo(gunProto, bench.Coords), containers.GetContainer(holster, HolsterContainer)));
            using var writer = new StringWriter();
            Assert.That(entMan.System<MapLoaderSystem>().TrySaveEntity(holster, writer));
            data = writer.ToString();
            entMan.DeleteEntity(holster);
        });
        await bench.RewriteItems(boxId, new List<string> { data });

        await bench.Send(new SafetyDepositWithdrawMessage(boxId));
        var boxes = await bench.BoxesInWorld(boxId);
        var holsters = await bench.StoredItems(HolsterProto);
        var guns = await bench.StoredItems(gunProto);
        Assert.That(boxes, Has.Count.EqualTo(1), "The withdrawal didn't hand out exactly one box.");
        Assert.That(holsters, Has.Count.EqualTo(1), "The holster module didn't come out exactly once.");
        Assert.That(guns, Has.Count.EqualTo(1), "The gun didn't come out exactly once.");
        Assert.That((await bench.Db.GetSafetyDepositBox(boxId))!.Items, Is.Empty);

        await pair.Server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var storage = entMan.System<SharedStorageSystem>();
            Assert.That(containers.IsEntityInContainer(guns[0]), Is.False, "The gun isn't at the box.");
            Assert.That(entMan.GetComponent<StorageComponent>(boxes[0]).Container.ContainedEntities, Is.EqualTo(holsters),
                "The holster module isn't in the box.");
            Assert.That(storage.CanInsert(boxes[0], guns[0], out _), Is.False);

            Assert.That(containers.TryRemoveFromContainer(holsters[0], force: true));
            Assert.That(containers.Insert(guns[0], containers.GetContainer(holsters[0], HolsterContainer)));
            Assert.That(storage.CanInsert(boxes[0], holsters[0], out _), Is.False, "The gun goes back in.");
        });

        await bench.Db.DeleteSafetyDepositBox(boxId);
        await pair.CleanReturnAsync();
    }
}
