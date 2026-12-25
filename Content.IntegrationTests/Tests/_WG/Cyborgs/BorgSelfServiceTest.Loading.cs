#nullable enable
using System.Linq;
using Content.Server._Mono.AmmoLoader;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.MachineMagnet;
using Content.Shared._Mono.AmmoLoader;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Ship ammunition, implanters and flatpacks in a cyborg's gripper hands, and a cell swap with none free.</summary>
public sealed partial class BorgSelfServiceTest
{
    private const string Munitions = "WGBorgModuleMunitions";
    private const string Treatment = "BorgModuleTreatment";
    private const string MissilePod = "WeaponTurretVanyk";
    private const string MissileMagazine = "VanykMagazine";
    private const string Loader = "AmmoLoader";
    private const string Flatpack = "SolarAssemblyFlatpack";
    private const string Unpacked = "SolarAssembly";

    /// <summary>A cell picked up off the floor with no gripper hand out: the old one is put down, and the module stays out.</summary>
    [Test]
    public async Task OldCellIsPutDownWithoutAFreeHandTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        EntityUid borg = default, old = default, cell = default, tool = default;

        await server.WaitAssertion(() =>
        {
            borg = SpawnBorg(entMan, map);
            old = containers.GetContainer(borg, "cell_slot").ContainedEntities.Single();
            tool = Select(entMan, borg, Construction);
            cell = entMan.SpawnAttachedTo(NewCell, map.GridCoords);
            entMan.System<LockSystem>().Unlock(borg, null);
            Assert.That(entMan.System<SharedWiresSystem>().TogglePanel(borg, entMan.GetComponent<WiresPanelComponent>(borg), true));
            Assert.That(entMan.System<WGBorgSelfInstallSystem>().TryStart(borg, cell));
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(containers.GetContainer(borg, "cell_slot").Contains(cell), "The new cell did not go in.");
            Assert.That(entMan.EntityExists(old) && !containers.IsEntityInContainer(old), "The old cell was not put down.");
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).SelectedModule, Is.EqualTo(tool), "The cyborg changed module.");
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A cyborg swaps the magazine of a loaded missile pod and keeps the old one in hand, puts that in an ammo loader, and the
    /// loader sends it to the pod.
    /// </summary>
    [Test]
    public async Task LoadsMissilePodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var slots = entMan.System<ItemSlotsSystem>();
            var borg = SpawnBorg(entMan, map);
            var module = Select(entMan, borg, Munitions);
            Assert.That(hands.EnumerateHeld(borg).All(entMan.HasComponent<HandPlaceholderComponent>), "The module hands out free ammunition.");

            var pod = entMan.SpawnAttachedTo(MissilePod, map.GridCoords);
            Assert.That(slots.TryGetSlot(pod, "gun_magazine", out var slot));
            var old = slot!.Item;
            Assert.That(old, Is.Not.Null, "Precondition: the pod comes loaded.");

            var magazine = entMan.SpawnAttachedTo(MissileMagazine, map.GridCoords);
            Grip(entMan, borg, magazine);
            Assert.That(hands.IsHolding(borg, magazine), "The cyborg can't pick up a missile magazine.");

            Use(entMan, borg, magazine, pod);
            Assert.That(slot.Item, Is.EqualTo(magazine), "The cyborg can't load a pod that has a magazine in it.");
            Assert.That(hands.IsHolding(borg, old), "The old magazine is not in the hand the new one came from.");

            var loader = entMan.SpawnAttachedTo(Loader, map.GridCoords);
            Assert.That(entMan.GetComponent<TransformComponent>(loader).Anchored, "Precondition: the loader is bolted down.");
            var stored = entMan.GetComponent<AmmoLoaderComponent>(loader);
            Use(entMan, borg, old!.Value, loader);
            Assert.That(stored.Container.Contains(old.Value), "The cyborg can't fill an ammo loader.");
            Assert.That(entMan.System<AmmoLoaderSystem>().TryTransferAmmoTo((loader, stored), pod), "The loader didn't load the pod.");
            Assert.That(slot.Item, Is.EqualTo(old));

            Assert.That(GripperHands(entMan, borg), Is.EqualTo(entMan.GetComponent<DroppableBorgModuleComponent>(module).Items.Count));
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The munitions hands take exactly what an ammo loader's magnet does. The types that work on ships start with the module,
    /// and so does the cyborg an AI ship carries; the others don't.
    /// </summary>
    [Test]
    public async Task MunitionsHandsTakeWhatLoadersDoTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var protos = server.ProtoMan;
            Assert.That(protos.Index<EntityPrototype>(Loader).TryComp<WGMachineMagnetComponent>(out var magnet, entMan.ComponentFactory));
            Assert.That(protos.Index<EntityPrototype>(Munitions).TryComp<DroppableBorgModuleComponent>(out var module, entMan.ComponentFactory));
            foreach (var hand in module!.Items)
                Assert.That(hand.Whitelist.Tags, Is.EquivalentTo(magnet!.Whitelist!.Tags!));

            foreach (var (type, starts) in new[] { ("engineering", true), ("mining", true), ("tsfengineer", true), ("pdvengineer", true),
                         ("WGViperEngineering", true), ("generic", false), ("medical", false), ("service", false), ("janitor", false) })
            {
                Assert.That(protos.Index<BorgTypePrototype>(type).DefaultModules.Any(id => id.Id == Munitions), Is.EqualTo(starts), type);
            }

            var ship = entMan.SpawnAttachedTo("WGBorgAiShip", map.GridCoords);
            Assert.That(entMan.GetComponent<BorgChassisComponent>(ship).ModuleContainer.ContainedEntities.Count(e => Proto(entMan, e) == Munitions),
                Is.EqualTo(1), "An AI ship's cyborg can't load its guns.");
            entMan.DeleteEntity(ship);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A medical cyborg implants a person from its treatment module, with a person's wait. No other module's hands take an
    /// implanter, and the module comes without one.
    /// </summary>
    [Test]
    public async Task MedicalCyborgImplantsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid borg = default, patient = default;

        await server.WaitAssertion(() =>
        {
            foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.ID != Treatment && proto.TryComp<DroppableBorgModuleComponent>(out var other, entMan.ComponentFactory))
                    Assert.That(other.Items.Any(hand => hand.Whitelist.Components?.Contains("Implanter") == true), Is.False, $"{proto.ID} takes implanters.");
            }

            // Side by side, so that they don't push each other about.
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            borg = entMan.SpawnAttachedTo("BorgChassisMedical", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            patient = entMan.SpawnAttachedTo(User, new EntityCoordinates(map.Grid.Owner, 1.5f, 0.5f));
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(entMan.SpawnAttachedTo(OldCell, map.GridCoords), containers.GetContainer(borg, "cell_slot"), force: true));
            Select(entMan, borg, Treatment);

            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.EnumerateHeld(borg).Any(entMan.HasComponent<ImplanterComponent>), Is.False, "The module hands out a free implanter.");
            var implanter = entMan.SpawnAttachedTo("LightImplanter", map.GridCoords);
            Grip(entMan, borg, implanter);
            Assert.That(hands.IsHolding(borg, implanter, out var hand), "The cyborg can't hold an implanter.");
            hands.TrySetActiveHand(borg, hand!.Name);
            Use(entMan, borg, implanter, patient);
            Assert.That(entMan.HasComponent<ImplantedComponent>(patient), Is.False, "Implanting took no time.");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ImplantedComponent>(patient, out var implanted), "The implant didn't go in.");
            Assert.That(implanted!.ImplantContainer.ContainedEntities.Select(e => Proto(entMan, e)), Does.Contain("LightImplant"));
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cyborg carries a flatpack with its construction module, puts it down and unpacks it with its multitool.</summary>
    [Test]
    public async Task UnpacksFlatpackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map);
            Select(entMan, borg, Construction);
            var pack = entMan.SpawnAttachedTo(Flatpack, map.GridCoords);
            Grip(entMan, borg, pack);
            Assert.That(hands.IsHolding(borg, pack), "The construction module can't hold a flatpack.");
            Assert.That(hands.TryDrop(borg, pack));

            Select(entMan, borg, Tool);
            Use(entMan, borg, Held(entMan, borg, "Multitool"), pack);
            var made = entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            var found = false;
            while (made.MoveNext(out _, out var meta, out var xform))
                found |= meta.EntityPrototype?.ID == Unpacked && xform.GridUid == map.Grid.Owner;

            Assert.That(found, "The cyborg can't unpack a flatpack.");
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }
}
