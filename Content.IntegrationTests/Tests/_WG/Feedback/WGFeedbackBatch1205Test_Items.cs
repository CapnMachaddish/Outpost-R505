#nullable enable
using System.Linq;
using System.Numerics;
using Content.Shared.Storage.Components;
using Content.Client.Damage;
using Content.Server._Starlight.Shadekin;
using Content.Shared._Goobstation.Factory;
using Content.Shared._Goobstation.Factory.Slots;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Server.Containers;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Server.Nutrition.Components;
using Content.Server.Spawners.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Kitchen;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Item and machine bug reports from the 2026-12-05 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1205ItemsTest
{
    /// <summary>Prototype fixes: #1805, #1652 and #1790's ore magnet.</summary>
    [Test]
    public async Task PrototypeFixesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            Assert.Multiple(() =>
            {
                Assert.That(proto.Index<EntityPrototype>("CutterMachine").Components
                    .ContainsKey(factory.GetComponentName<OreSiloClientComponent>()),
                    Is.True, "#1805: a material silo can't link the cutter machine.");

                Assert.That(proto.Index<EntityPrototype>("ClothingHeadHatHoodRad").Components
                    .ContainsKey(factory.GetComponentName<IngestionBlockerComponent>()),
                    Is.True, "#1652: you can eat through a radiation hood.");

                Assert.That(proto.Index<EntityPrototype>("MachineOreMagnet")
                    .TryGetComponent<EmptyOnMachineDeconstructComponent>(out var empty, factory)
                    && empty.Containers.Contains("storagebase"),
                    Is.True, "#1790: taking an ore magnet apart deletes its ore.");

                Assert.That(proto.Index<LoadoutPrototype>("MercenaryIrohLoadout").Price, Is.EqualTo(30000),
                    "#1662: the mercenary Iroh loadout isn't 30000.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1680: the tech disk printer's per-cycle spawner deletes itself instead of piling up.</summary>
    [Test]
    public async Task TechDiskPrinterSpawnerCleansUpTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid marker = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>("SpawnLootTechDiskPrinter")
                .TryGetComponent<RandomSpawnerComponent>(out var spawner, server.EntMan.ComponentFactory)
                && spawner.DeleteSpawnerAfterSpawn, Is.True);
            marker = server.EntMan.SpawnAttachedTo("SpawnLootTechDiskPrinter", map.GridCoords);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.Deleted(marker), Is.True, "each print cycle leaves its spawner behind."));

        await pair.CleanReturnAsync();
    }

    /// <summary>#1792: two knives finishing on one plate in the same tick drop its fragments once.</summary>
    [Test]
    public async Task ParallelButcheringDropsOnceTest()
    {
        const string fragment = "ArmorPlateEconomy3Fragment";
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        EntityUid plate = default;
        await server.WaitAssertion(() =>
        {
            plate = em.SpawnAttachedTo("ArmorPlateEconomy3", map.GridCoords);
            var doAfter = server.System<SharedDoAfterSystem>();
            for (var i = 0; i < 2; i++)
            {
                var user = em.SpawnAttachedTo("MobHuman", map.GridCoords);
                var knife = em.SpawnAttachedTo("KitchenKnife", map.GridCoords);
                Assert.That(doAfter.TryStartDoAfter(
                    new DoAfterArgs(em, user, 0.5f, new SharpDoAfterEvent(), knife, target: plate, used: knife)), Is.True);
            }
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var fragments = 0;
            var query = em.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == fragment && !em.IsQueuedForDeletion(uid))
                    fragments++;
            }

            Assert.That(em.Deleted(plate), Is.True, "the plate wasn't butchered.");
            Assert.That(fragments, Is.EqualTo(4), "two knives finishing together each dropped the fragments.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1790: a borg with no module selected can dump an ore magnet out on the ground.</summary>
    [Test]
    public async Task HandlessBorgDumpsOreMagnetTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            // A tile off: spawned inside the static magnet, physics pushes the borg out and breaks the do-after on move.
            var borg = em.SpawnAttachedTo("BorgChassisSelectable", map.GridCoords.Offset(new Vector2(1f, 0f)));
            // The bare test chassis (no brain, no cell) loses its interaction checks between ticks, so the dump runs
            // instantly here; it must still start, which before #1790 it didn't for a user with no hands.
            server.System<TagSystem>().AddTag(borg, "InstantDoAfters");
            var magnet = em.SpawnAttachedTo("MachineOreMagnet", map.GridCoords);
            var ore = em.SpawnAttachedTo("SteelOre1", map.GridCoords);
            Assert.That(em.GetComponent<HandsComponent>(borg).Count, Is.Zero);
            Assert.That(server.System<SharedStorageSystem>().Insert(magnet, ore, out _, playSound: false), Is.True);

            var dump = server.ResolveDependency<ILocalizationManager>().GetString("dump-verb-name");
            var verb = server.System<SharedVerbSystem>().GetLocalVerbs(magnet, borg, typeof(AlternativeVerb))
                .SingleOrDefault(v => v.Text == dump);
            Assert.That(verb, Is.Not.Null, "a borg gets no dump verb on the ore magnet.");
            verb!.Act!.Invoke();

            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(ore), Is.False,
                "a borg with empty hands couldn't dump the ore magnet.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>#1633: a lit flare's light reaches a shadekin's light exposure on the server.</summary>
    [Test]
    public async Task LitFlareRaisesLightExposureTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var shadekin = server.System<ShadekinSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var flare = em.SpawnAttachedTo("Flare", map.GridCoords.Offset(new Vector2(1f, 0f)));
            var before = shadekin.GetLightExposure(mob);

            Assert.That(server.System<ExpendableLightSystem>()
                .TryActivate((flare, em.GetComponent<ExpendableLightComponent>(flare))), Is.True);
            Assert.That(shadekin.GetLightExposure(mob), Is.GreaterThan(before),
                "a lit flare adds nothing to light exposure.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1820: safety deposit boxes refuse elite hardsuits but still take CBURN and its ERT variants.</summary>
    [Test]
    public async Task SafetyDepositRefusesEliteHardsuitsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var box = em.SpawnAttachedTo("SafetyDepositBoxLarge", map.GridCoords);
            var allowList = em.GetComponent<SafetyDepositAllowListComponent>(box);
            var system = server.System<SafetyDepositAllowListSystem>();

            bool Refused(string id) => system.IsRefused((box, allowList), em.SpawnAttachedTo(id, map.GridCoords));

            Assert.Multiple(() =>
            {
                foreach (var id in new[]
                         {
                             "ClothingOuterHardsuitERTLeader", "ClothingOuterHardsuitSyndieCommander",
                             "ClothingOuterHardsuitVizier", "ClothingOuterHardsuitSyndieElite",
                             "ClothingOuterHardsuitDeathsquad",
                         })
                {
                    Assert.That(Refused(id), Is.True, $"{id} can be saved.");
                }

                foreach (var id in new[] { "ClothingOuterHardsuitCBURN", "ClothingOuterHardsuitERTEngineer" })
                {
                    Assert.That(Refused(id), Is.False, $"{id} is refused.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1593: first aid and combat kits take surgical tools but not knives.</summary>
    [Test]
    public async Task MedkitsTakeSurgicalToolsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var storage = server.System<SharedStorageSystem>();
            Assert.Multiple(() =>
            {
                foreach (var kitId in new[] { "Medkit", "MedkitCombat" })
                {
                    var kit = em.SpawnAttachedTo(kitId, map.GridCoords);
                    Assert.That(storage.CanInsert(kit, em.SpawnAttachedTo("Scalpel", map.GridCoords), out _), Is.True,
                        $"a scalpel doesn't go in a {kitId}.");
                    Assert.That(storage.CanInsert(kit, em.SpawnAttachedTo("KitchenKnife", map.GridCoords), out _), Is.False,
                        $"a kitchen knife goes in a {kitId}.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1673: a robotic arm's item input puts parts into a press's entity storage.</summary>
    [Test]
    public async Task PressTakesPartsFromAutomationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var press = em.SpawnAttachedTo("IndustrialPressEconomyElectronics", map.GridCoords);
            var part = em.SpawnAttachedTo("MatterBinEconomy1", map.GridCoords);
            var slots = em.GetComponent<AutomationSlotsComponent>(press).Slots;

            Assert.That(slots.OfType<AutomatedMaterialStorage>().Any(), Is.True, "the press lost its material input.");
            var input = slots.OfType<AutomatedContainer>().SingleOrDefault(s => s.ContainerId == "entity_storage");
            Assert.That(input, Is.Not.Null, "the press has no item input.");
            Assert.That(input!.Input?.Id, Is.EqualTo("AutomationSlotInput"));
            Assert.That(input.Insert(part), Is.True);
            Assert.That(server.System<SharedContainerSystem>().GetContainer(press, "entity_storage").Contains(part), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1605: a barricade repaired to full health still draws its body.</summary>
    [Test]
    public async Task RepairedBarricadeStaysVisibleTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        EntityUid barricade = default;
        NetEntity net = default;
        await server.WaitPost(() =>
        {
            barricade = em.SpawnAttachedTo("CMBarricadeMetal", map.GridCoords);
            net = em.GetNetEntity(barricade);
        });
        await pair.RunTicksSync(10);

        (bool Visible, string? State) Body()
        {
            var uid = client.EntMan.GetEntity(net);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
            var key = client.EntMan.GetComponent<DamageVisualsComponent>(uid).TargetLayerMapKeys[0];
            var sprites = client.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((uid, sprite), key, out var index, false), Is.True);
            return (sprite[index].Visible, sprites.LayerGetRsiState((uid, sprite), index).Name);
        }

        await server.WaitPost(() =>
        {
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(barricade, new DamageSpecifier(blunt, 200), ignoreResistances: true);
        });
        await pair.RunSeconds(2);
        await client.WaitAssertion(() => Assert.That(Body(), Is.EqualTo((true, "DamageOverlay_4"))));

        await server.WaitPost(() =>
            server.System<DamageableSystem>().SetAllDamage(barricade, em.GetComponent<DamageableComponent>(barricade), 0));
        await pair.RunSeconds(2);
        await client.WaitAssertion(() => Assert.That(Body(), Is.EqualTo((true, "DamageOverlay_0")),
            "a barricade repaired to full health hides its only visible layer."));

        await pair.CleanReturnAsync();
    }
}
