#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Cloning;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Materials;
using Content.Server.Temperature.Components;
using Content.Server.Traits;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Warmth;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The Shelf-Born trait: for a Moyo only, it takes away the seal against vacuum, the core charge, the cost of running
/// and regrowth, on a clone too. An ordinary hardsuit is then safe in air and in vacuum, and vacuum without one is not.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoShelfBornSystem))]
public sealed class MoyoShelfBornTest : WolfmedGameTest
{
    private const string Trait = "WGShelfBorn";

    [Test]
    public async Task TraitTakesTheDeepAwayTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var shelfBorn = SpawnWithTrait(map, "WGMobMoyo", "WGMoyo");
            var human = SpawnWithTrait(map, "MobHuman", "Human");
            AssertShelfBorn(SEntMan, shelfBorn);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<WGWarmthComponent>(shelfBorn).OwnHeatTrapped, Is.Null, "A hardsuit still says it will cook a Shelf-Born Moyo.");
                Assert.That(SEntMan.HasComponent<WGMoyoDeepBlueComponent>(shelfBorn), "The trait took the deep-blue too.");
                Assert.That(SEntMan.HasComponent<WGMoyoShelfBornComponent>(human), Is.False, "A human took the Moyo's trait.");
            });
        });
    }

    /// <summary>A full Moyo starts to grow a lost arm at once, and a Shelf-Born one never does.</summary>
    [Test]
    public async Task LostArmDoesNotGrowBackTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        EntityUid full = default, shelfBorn = default;
        await Server.WaitPost(() =>
        {
            full = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            shelfBorn = SpawnWithTrait(map, "WGMobMoyo", "WGMoyo");
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            foreach (var moyo in new[] { full, shelfBorn })
            {
                var arm = Server.System<SharedBodySystem>().GetBodyChildrenOfType(moyo, BodyPartType.Arm).First().Id;
                Assert.That(Server.System<AmputationSystem>().TryAmputate(moyo, arm), "The arm did not come off.");
                var growth = SEntMan.GetComponent<WGMoyoRegrowthComponent>(moyo);
                Server.System<WGMoyoRegrowthSystem>().Grow((moyo, growth), SEntMan.GetComponent<BodyComponent>(moyo),
                    SEntMan.GetComponent<BloodstreamComponent>(moyo), 1f);
            }

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<WGMoyoRegrowthComponent>(full).Growing, Is.Not.Null, "A full Moyo's arm did not start to grow.");
                Assert.That(SEntMan.GetComponent<WGMoyoRegrowthComponent>(shelfBorn).Growing, Is.Null, "A Shelf-Born Moyo's arm started to grow.");
            });
        });
    }

    [TestCase(false, 120f)]
    [TestCase(true, 60f)]
    public async Task HardsuitIsSafeTest(bool vacuum, float seconds)
    {
        await Server.WaitIdleAsync();
        var map = vacuum ? await CreateVacuumTestMap() : await CreateTestMap();
        EntityUid moyo = default;
        await Server.WaitAssertion(() =>
        {
            moyo = SpawnWithTrait(map, "WGMobMoyo", "WGMoyo");
            var inventory = Server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(moyo, SEntMan.SpawnAttachedTo("ClothingOuterHardsuitBasic", map.GridCoords), "outerClothing", force: true), "Could not put the suit on.");
            Assert.That(inventory.TryEquip(moyo, SEntMan.SpawnAttachedTo("ClothingHeadHelmetHardsuitBasic", map.GridCoords), "head", force: true), "Could not put the helmet on.");
        });

        await Pair.RunSeconds(seconds);
        await Server.WaitAssertion(() =>
        {
            var skin = SEntMan.GetComponent<TemperatureComponent>(moyo).CurrentTemperature;
            var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(moyo).NormalBodyTemperature;
            Assert.Multiple(() =>
            {
                Assert.That(skin, Is.InRange(normal - 5f, normal + 1.6f), $"The hardsuit left a Shelf-Born Moyo at {skin} K.");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(moyo).TotalDamage, Is.EqualTo(FixedPoint2.Zero), "The hardsuit did not keep it from harm.");
                Assert.That(SEntMan.GetComponent<WGMoyoFeelComponent>(moyo).Warnings, Is.Zero, "The body warned of a suit that is safe.");
            });
        });
    }

    [Test]
    public async Task VacuumIsNotSafeTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateVacuumTestMap();
        EntityUid full = default, shelfBorn = default;
        await Server.WaitPost(() =>
        {
            full = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            shelfBorn = SpawnWithTrait(map, "WGMobMoyo", "WGMoyo");
        });

        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<DamageableComponent>(full).TotalDamage, Is.EqualTo(FixedPoint2.Zero), "Vacuum hurt a full Moyo.");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(shelfBorn).TotalDamage, Is.GreaterThan(FixedPoint2.New(5)), "Vacuum did not hurt a Shelf-Born Moyo.");
                Assert.That(SEntMan.GetComponent<TemperatureComponent>(shelfBorn).CurrentTemperature, Is.LessThan(280f), "Vacuum did not chill a Shelf-Born Moyo.");
            });
        });
    }

    [Test]
    public async Task CloneIsShelfBornTooTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            var source = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            entMan.System<TraitSystem>().WgApplyProfileTraits(source, session,
                HumanoidCharacterProfile.DefaultWithSpecies("WGMoyo").WithTraitPreference(Trait, server.ProtoMan));

            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, source, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);

            var cloning = entMan.System<GeneticCloningSystem>();
            var record = cloning.CreateRecord(source, out var failReason);
            Assert.That(record, Is.Not.Null, failReason);

            var pod = entMan.SpawnAttachedTo("CloningPod", map.GridCoords);
            var podComp = entMan.GetComponent<CloningPodComponent>(pod);
            entMan.System<MaterialStorageSystem>().TryChangeMaterialAmount(pod, podComp.RequiredMaterial, 100000);
            Assert.That(cloning.TryCloning(pod, record!, podComp), Is.True, "The pod refused the record.");
            AssertShelfBorn(entMan, podComp.BodyContainer.ContainedEntity!.Value);
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertShelfBorn(IEntityManager entMan, EntityUid moyo)
    {
        Assert.Multiple(() =>
        {
            Assert.That(entMan.HasComponent<WGMoyoShelfBornComponent>(moyo), "The body is not Shelf-Born.");
            Assert.That(entMan.HasComponent<WGSealedMembraneComponent>(moyo), Is.False, "The membrane still seals.");
            Assert.That(entMan.HasComponent<PressureImmunityComponent>(moyo), Is.False, "Pressure still does nothing.");
            Assert.That(entMan.GetComponent<BarotraumaComponent>(moyo).HasImmunity, Is.False, "Pressure still does nothing.");
            Assert.That(entMan.HasComponent<WGMoyoExertionComponent>(moyo), Is.False, "Running still costs water.");
            Assert.That(entMan.HasComponent<WGMoyoCoreChargeComponent>(moyo), Is.False, "The core still charges.");
            Assert.That(entMan.GetComponent<WGMoyoRegrowthComponent>(moyo).Slots, Is.Empty, "Limbs still grow back.");
        });
        AssertHumanCold(entMan, moyo);
        Assert.That(ChargeActions(entMan, moyo), Is.Empty, "Open Deep-Core is still on the bar.");
    }

    /// <summary>Cold and pressure do to it what they do to a human, and Wolfmed's cold lines follow.</summary>
    private static void AssertHumanCold(IEntityManager entMan, EntityUid moyo)
    {
        var protos = IoCManager.Resolve<IPrototypeManager>();
        var human = protos.Index<EntityPrototype>("MobHuman");
        Assert.That(human.TryComp<TemperatureComponent>(out var humanTemperature, entMan.ComponentFactory));
        Assert.That(human.TryComp<TemperatureSpeedComponent>(out var humanSpeed, entMan.ComponentFactory));
        Assert.That(human.TryComp<BarotraumaComponent>(out var humanPressure, entMan.ComponentFactory));
        var temperature = entMan.GetComponent<TemperatureComponent>(moyo);
        var lines = entMan.System<WolfmedBodyTemperatureSystem>().GetLines(moyo);
        Assert.Multiple(() =>
        {
            Assert.That(temperature.ColdDamageThreshold, Is.EqualTo(humanTemperature!.ColdDamageThreshold), "The cold starts to hurt it at another line than a human's.");
            Assert.That(temperature.ColdDamage.DamageDict, Is.EquivalentTo(humanTemperature.ColdDamage.DamageDict), "The cold hurts it more or less than a human.");
            Assert.That(entMan.GetComponent<TemperatureSpeedComponent>(moyo).Thresholds, Is.EquivalentTo(humanSpeed!.Thresholds), "The cold slows it unlike a human.");
            Assert.That(entMan.GetComponent<BarotraumaComponent>(moyo).Damage.DamageDict, Is.EquivalentTo(humanPressure!.Damage.DamageDict), "Pressure hurts it more or less than a human.");
            Assert.That(lines?.ColdDown, Is.GreaterThan(temperature.ColdDamageThreshold), "The hypothermia lines did not follow.");
        });
    }

    /// <summary>The body's Open Deep-Core actions that are not on their way out.</summary>
    private static List<EntityUid> ChargeActions(IEntityManager entMan, EntityUid moyo)
    {
        var found = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID == "WGActionMoyoCharge" && xform.ParentUid == moyo && !entMan.IsQueuedForDeletion(uid))
                found.Add(uid);
        }

        return found;
    }

    private EntityUid SpawnWithTrait(TestMapData map, string body, string species)
    {
        var mob = SEntMan.SpawnAttachedTo(body, map.GridCoords);
        Server.System<TraitSystem>().WgApplyProfileTraits(mob, ServerSession!,
            HumanoidCharacterProfile.DefaultWithSpecies(species).WithTraitPreference(Trait, SProtoMan));
        return mob;
    }
}