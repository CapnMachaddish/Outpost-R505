#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Shitmed.Medical.Surgery;
using Content.Server._WG.BodyRig;
using Content.Server._WG.HeldBreath;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Server._WG.Numob;
using Content.Server._WG.RaceReptilian;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Body;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Humanoid;
using Content.Server.Medical;
using Content.Server.NightVision;
using Content.Server.Power.EntitySystems;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._Mono.Claws.Components;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.HeldBreath;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Drugs;
using Content.Shared.DoAfter;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Flash;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Speech.Muting;
using Content.Shared.Overlays;
using Content.Shared.Power.Components;
using Content.Shared.Preferences;
using Content.Shared.Rejuvenate;
using Content.Shared.Sericulture;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Content.Shared.Tag;
using Content.Shared.Traits.Assorted;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>Picked organs in a body: they go where they were picked for, work while they are in it, and stop when they aren't.</summary>
[TestFixture]
[TestOf(typeof(InnateOrganSystem))]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class InnateOrganTest
{
    private RobustIntegrationTest.ServerIntegrationInstance _server = default!;
    private EntityCoordinates _at;

    private IEntityManager Ent => _server.EntMan;
    private SharedBodySystem Bodies => _server.System<SharedBodySystem>();

    private static WGOrganPick Pick(string option, WGAugmentPlace? host = null) => new(option, host ?? WGAugmentSlot.Chest);

    /// <summary>Runs a check on the server, on a map of its own, and what follows it over time.</summary>
    private async Task Run(Action test, Func<Task>? after = null)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        await _server.WaitAssertion(test);
        if (after != null)
            await after();

        await _server.WaitPost(() => Ent.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    private EntityUid Spawn(string mob, params WGOrganPick[] picks)
    {
        var body = Ent.SpawnAttachedTo(mob, _at);
        Load(body, mob["Mob".Length..], picks);
        return body;
    }

    private void Load(EntityUid body, string species, params WGOrganPick[] picks)
    {
        _server.System<HumanoidAppearanceSystem>().LoadProfile(body,
            HumanoidCharacterProfile.DefaultWithSpecies(species).WithInnateOrgans(picks));
    }

    private List<EntityUid> Organs(EntityUid body, string slot)
    {
        return Bodies.GetBodyOrgans(body).Where(organ => organ.Component.SlotId == slot).Select(organ => organ.Id).ToList();
    }

    private EntityUid Organ(EntityUid body, string slot)
    {
        var organs = Organs(body, slot);
        Assert.That(organs, Has.Count.EqualTo(1), $"One organ in {slot}.");
        return organs[0];
    }

    private BodyPartType PartOf(EntityUid organ) => Ent.GetComponent<BodyPartComponent>(Ent.GetComponent<TransformComponent>(organ).ParentUid).PartType;

    private EntityUid Limb(EntityUid body, BodyPartType type)
    {
        return Bodies.GetBodyChildrenOfType(body, type, symmetry: BodyPartSymmetry.Left).First().Id;
    }

    /// <summary>Takes a limb off, and returns how to put it back.</summary>
    private Action Sever(EntityUid limb)
    {
        var (on, slot) = Bodies.GetParentPartAndSlotOrNull(limb)!.Value;
        Assert.That(Bodies.DetachPart(on, slot, limb), Is.True);
        return () => Assert.That(Bodies.AttachPart(on, slot, limb), Is.True);
    }

    private void Equip(EntityUid body, string item, string slot)
    {
        var inventory = _server.System<InventorySystem>();
        inventory.TryUnequip(body, slot, silent: true, force: true);
        Assert.That(inventory.TryEquip(body, Ent.SpawnAttachedTo(item, _at), slot, silent: true, force: true), Is.True, $"{item} doesn't go on.");
    }

    private FixedPoint2 Damage(EntityUid body, string type) => _server.System<SharedMeleeWeaponSystem>().GetDamage(body, body).DamageDict.GetValueOrDefault(type);

    private FixedPoint2 Held(EntityUid gland)
    {
        Assert.That(_server.System<SharedSolutionContainerSystem>().TryGetSolution(gland, "venom", out _, out var venom), Is.True);
        return venom!.Volume;
    }

    private void Ready(EntityUid body, EntityUid gland)
    {
        Ent.EventBus.RaiseLocalEvent(gland, new WGReadyStrikeActionEvent { Performer = body });
    }

    private bool IsReady(EntityUid gland) => Ent.GetComponent<WGStrikeGlandComponent>(gland).ReadyUntil != null;

    private void Hit(EntityUid user, params EntityUid[] targets)
    {
        Ent.EventBus.RaiseLocalEvent(user, new MeleeHitEvent(targets.ToList(), user, user, new DamageSpecifier(), null));
    }

    #region Building

    [Test]
    public async Task OrgansGoWherePickedTest()
    {
        await Run(() =>
        {
            var body = Spawn("MobHuman", Pick("WGNitrogenLungs"), Pick("WGVenomGland", WGAugmentSlot.LeftHand), Pick("WGMovedKidneys", WGAugmentSlot.RightLeg));
            Assert.Multiple(() =>
            {
                Assert.That(Ent.GetComponent<MetaDataComponent>(Organ(body, "lungs")).EntityPrototype!.ID, Is.EqualTo("WGOrganNitrogenLungs"));
                Assert.That(PartOf(Organ(body, "wg_innate_venom")), Is.EqualTo(BodyPartType.Hand));
                Assert.That(PartOf(Organ(body, "kidneys")), Is.EqualTo(BodyPartType.Leg));
                Assert.That(Bodies.GetBodyChildren(body).Count(part => part.Component.Organs.ContainsKey("kidneys")), Is.EqualTo(1),
                    "The torso has no empty slot left for them.");
            });

            // Fewer picks give the body its own back.
            Load(body, "Human");
            Assert.Multiple(() =>
            {
                Assert.That(Ent.GetComponent<MetaDataComponent>(Organ(body, "lungs")).EntityPrototype!.ID, Is.EqualTo("OrganHumanLungs"));
                Assert.That(Organs(body, "wg_innate_venom"), Is.Empty);
                Assert.That(PartOf(Organ(body, "kidneys")), Is.EqualTo(BodyPartType.Torso));
                Assert.That(Ent.GetComponent<WGStrikerComponent>(body).Glands, Is.Empty);
            });
        });
    }

    /// <summary>Loading the profile again leaves the organs as they are, and doesn't grow back one cut out. A rejuvenation does.</summary>
    [Test]
    public async Task LostOrgansStayLostTest()
    {
        await Run(() =>
        {
            var picks = new[] { Pick("WGProducerGland", WGAugmentSlot.LeftArm), Pick("WGNightEyes", WGAugmentSlot.Head), Pick("WGMovedStomach", WGAugmentSlot.LeftLeg) };
            var body = Spawn("MobHuman", picks);
            var eyes = Organ(body, "eyes");
            Load(body, "Human", picks);
            Assert.That(Organ(body, "eyes"), Is.EqualTo(eyes));

            Assert.That(Bodies.RemoveOrgan(eyes), Is.True);
            Sever(Limb(body, BodyPartType.Leg));
            Load(body, "Human", picks);
            Assert.That(Organs(body, "eyes"), Is.Empty);
            Assert.That(Organs(body, "stomach"), Is.Empty);
            Assert.That(Organs(body, "wg_innate_producer"), Has.Count.EqualTo(1));

            Ent.EventBus.RaiseLocalEvent(body, new RejuvenateEvent());
            Assert.Multiple(() =>
            {
                Assert.That(Ent.GetComponent<MetaDataComponent>(Organ(body, "eyes")).EntityPrototype!.ID, Is.EqualTo("WGOrganNightEyes"));
                Assert.That(PartOf(Organ(body, "stomach")), Is.EqualTo(BodyPartType.Leg));
                Assert.That(Ent.HasComponent<NightVisionComponent>(body), Is.True);
            });
        });
    }

    /// <summary>The analyzer names a hurt added organ, not the slot made for it.</summary>
    [Test]
    public async Task HurtAddedOrganIsNamedOnTheAnalyzerTest()
    {
        await Run(() =>
        {
            var body = Spawn("MobHuman", Pick("WGMendingMarrow"));
            Ent.GetComponent<WolfmedOrganComponent>(Organ(body, "wg_innate_marrow")).Health = FixedPoint2.New(1);

            var line = WolfmedVitalsText.VitalsLine(_server.System<HealthAnalyzerSystem>().BuildVitals(body)!);
            Assert.That(line, Does.Contain("Mending marrow impaired").And.Not.Contain("wg_innate"));
        });
    }

    [Test]
    public async Task SmallStomachTest()
    {
        await Run(() =>
        {
            var solutions = _server.System<SharedSolutionContainerSystem>();
            FixedPoint2 Room(EntityUid body)
            {
                Assert.That(solutions.TryGetSolution(Organ(body, "stomach"), StomachSystem.DefaultSolutionName, out _, out var stomach), Is.True);
                return stomach!.MaxVolume;
            }

            Assert.That(Room(Spawn("MobHuman", Pick("WGSmallStomach"))), Is.EqualTo(Room(Spawn("MobHuman")) / 2));
        });
    }

    #endregion

    /// <summary>Gills get enough from the water a diver breathes. Ordinary lungs don't.</summary>
    [Test]
    public async Task GillsBreatheUnderwaterTest()
    {
        await Run(() =>
        {
            var water = _server.System<Content.Server._WG.RaceFeroxi.FinTow.WGFinTowSystem>();
            Assert.That(water.HasAir(Spawn("MobHuman", Pick("WGGills"))), Is.True);
            Assert.That(water.HasAir(Spawn("MobHuman")), Is.False);
        });
    }

    /// <summary>The lungs breathe their gas and suffocate on another.</summary>
    [TestCase("WGNitrogenLungs", Gas.Nitrogen, Gas.Oxygen)]
    [TestCase("WGVerdantLungs", Gas.CarbonDioxide, Gas.Nitrogen)]
    [TestCase("WGVerdantLungs", Gas.Oxygen, Gas.Nitrogen)]
    [TestCase("WGPlasmaLungs", Gas.Plasma, Gas.Oxygen)]
    [TestCase("WGPlasmaLungs", Gas.Plasma, Gas.Nitrogen)]
    [TestCase("WGGills", Gas.Oxygen, Gas.Nitrogen)]
    [TestCase("WGGills", Gas.WaterVapor, Gas.Nitrogen)]
    [TestCase(null, Gas.Oxygen, Gas.WaterVapor)]
    [TestCase(null, Gas.Oxygen, Gas.Nitrogen)]
    public async Task LungsBreatheTheirGasTest(string? lungs, Gas breathes, Gas not)
    {
        await Run(() =>
        {
            var respirator = _server.System<RespiratorSystem>();
            var body = lungs == null ? Spawn("MobHuman") : Spawn("MobHuman", Pick(lungs));
            Assert.That(respirator.CanMetabolizeGas(body, Air(breathes)), Is.True, $"It breathes {breathes}.");
            Assert.That(respirator.CanMetabolizeGas(body, Air(not)), Is.False, $"It suffocates on {not}.");
        });

        static GasMixture Air(Gas gas)
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.SetMoles(gas, Atmospherics.MolesCellStandard);
            return air;
        }
    }

    /// <summary>Oxygen poisons nitrogen and plasma breathers, and what they lack is what their alert names.</summary>
    [TestCase("Human", "WGNitrogenLungs", Gas.Nitrogen, Gas.Oxygen, "LowNitrogen")]
    [TestCase("Human", "WGPlasmaLungs", Gas.Plasma, Gas.Oxygen, "WGLowPlasma")]
    [TestCase("Vox", null, Gas.Nitrogen, Gas.Oxygen, "LowNitrogen")]
    [TestCase("Human", null, Gas.Oxygen, Gas.Nitrogen, "WGWolfmedCantBreatheAir")]
    public async Task WrongGasTest(string species, string? lungs, Gas breathes, Gas not, string alert)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        var poisoned = not == Gas.Oxygen;
        EntityUid body = default;
        await _server.WaitAssertion(() =>
        {
            body = lungs == null ? Spawn($"Mob{species}") : Spawn($"Mob{species}", Pick(lungs));
            var mixed = new GasMixture(1000) { Temperature = Atmospherics.T20C };
            mixed.SetMoles(breathes, 32);
            mixed.SetMoles(Gas.Oxygen, mixed.GetMoles(Gas.Oxygen) + 9);
            Assert.That(_server.System<RespiratorSystem>().CanMetabolizeGas(body, mixed), Is.EqualTo(!poisoned), "Their gas with oxygen in it.");

            var air = new GasMixture(1000) { Temperature = Atmospherics.T20C };
            air.SetMoles(not, 40);
            _server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        await pair.RunSeconds(25);
        await _server.WaitAssertion(() =>
        {
            var shown = _server.System<AlertsSystem>().GetActiveAlerts(body)!.Values.Select(state => state.Type.Id).ToArray();
            var poison = Ent.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault("Poison").Float();
            Assert.Multiple(() =>
            {
                Assert.That(shown, Has.Member(alert));
                Assert.That(shown.Contains("Toxins"), Is.EqualTo(poisoned));
                Assert.That(poison, poisoned ? Is.GreaterThan(1) : Is.LessThan(1));
            });
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A held breath keeps bad air out until it runs out, and then lets it in.</summary>
    [Test]
    public async Task HoldBreathTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        float Poison() => Ent.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault("Poison").Float();
        void Toggle() => Ent.EventBus.RaiseLocalEvent(body, new WGHoldBreathActionEvent { Performer = body });
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.HasComponent<WGHeldBreathComponent>(Spawn("MobHuman")), Is.False);
            body = Spawn("MobHuman", Pick("WGNitrogenLungs"));
            var air = new GasMixture(1000) { Temperature = Atmospherics.T20C };
            air.SetMoles(Gas.Oxygen, 40);
            _server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            Assert.That(Ent.GetComponent<WGHeldBreathComponent>(body).ActionEntity, Is.Not.Null);
            Toggle();
            Assert.That(Ent.GetComponent<WGHeldBreathComponent>(body).Holding, Is.True);
        });
        await pair.RunSeconds(12);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.GetComponent<WGHeldBreathComponent>(body).Holding, Is.True);
            Assert.That(Poison(), Is.Zero, "It breathes nothing in.");
        });
        await pair.RunSeconds(16);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.GetComponent<WGHeldBreathComponent>(body).Holding, Is.False, "It gave out.");
            Assert.That(Poison(), Is.GreaterThan(0));

            var action = Ent.GetComponent<WGHeldBreathComponent>(body).ActionEntity!.Value;
            Assert.That(Bodies.RemoveOrgan(Organ(body, "lungs")), Is.True);
            Assert.That(Ent.HasComponent<WGHeldBreathComponent>(body), Is.False, "The action goes with the lungs.");
            Assert.That(_server.System<SharedActionsSystem>().GetActions(body).Select(owned => owned.Id), Has.No.Member(action));
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The survival box follows the lungs, then the species.</summary>
    [Test]
    public async Task LungsDecideTheGasIssuedTest()
    {
        await Run(() =>
        {
            var proto = _server.ProtoMan;
            Assert.Multiple(() =>
            {
                Assert.That(InnateOrganRules.Breathes("Human", new[] { Pick("WGNitrogenLungs") }, proto), Is.EqualTo(WGBreath.Nitrogen));
                Assert.That(InnateOrganRules.Breathes("Human", new[] { Pick("WGProducerGland") }, proto), Is.EqualTo(WGBreath.Oxygen));
                Assert.That(InnateOrganRules.Breathes("Vox", new[] { Pick("WGVerdantLungs") }, proto), Is.EqualTo(WGBreath.Oxygen));
                Assert.That(InnateOrganRules.Breathes("Vox", [], proto), Is.EqualTo(WGBreath.Nitrogen));
                Assert.That(InnateOrganRules.Breathes("Feroxi", [], proto), Is.EqualTo(WGBreath.Water));
                Assert.That(InnateOrganRules.Breathes("Feroxi", new[] { Pick("WGNitrogenLungs") }, proto), Is.EqualTo(WGBreath.Nitrogen));
                Assert.That(_server.System<InnateOrganSystem>().Breathes(Spawn("MobHuman", Pick("WGNitrogenLungs"))), Is.EqualTo(WGBreath.Nitrogen));
            });
        });
    }

    #region Grants

    /// <summary>What an organ gives goes with the limb it is in, and comes back with it.</summary>
    [Test]
    public async Task AbilityFollowsTheLimbTest()
    {
        await Run(() =>
        {
            var body = Spawn("MobHuman", Pick("WGProducerGland", WGAugmentSlot.LeftArm), Pick("WGVenomGland", WGAugmentSlot.LeftArm));
            var gland = Ent.GetComponent<WGStrikeGlandComponent>(Organ(body, "wg_innate_venom"));
            Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.True);
            Assert.That(gland.ActionEntity, Is.Not.Null);

            var reattach = Sever(Limb(body, BodyPartType.Arm));
            Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.False);
            Assert.That(Ent.HasComponent<WGOrganGrantsComponent>(body) && Ent.GetComponent<WGOrganGrantsComponent>(body).Sources.Count > 0, Is.False);
            Assert.That(gland.ActionEntity, Is.Null);

            reattach();
            Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.True);
            Assert.That(gland.ActionEntity, Is.Not.Null);
        });
    }

    /// <summary>One organ's loss takes away neither what the species has nor what another organ still gives.</summary>
    [Test]
    public async Task SharedAbilitiesStayTest()
    {
        await Run(() =>
        {
            void Insert(EntityUid body, BodyPartType limb, out EntityUid organ)
            {
                var part = Limb(body, limb);
                Bodies.TryCreateOrganSlot(part, "wg_innate_producer", out _);
                organ = Ent.SpawnAttachedTo("WGOrganProducerGland", _at);
                Assert.That(Bodies.InsertOrgan(part, organ, "wg_innate_producer"), Is.True);
            }

            var arachnid = Spawn("MobArachnid");
            Insert(arachnid, BodyPartType.Arm, out var extra);
            Bodies.RemoveOrgan(extra);
            Assert.That(Ent.HasComponent<SericultureComponent>(arachnid), Is.True, "An arachnid spins by nature.");

            var human = Spawn("MobHuman");
            Insert(human, BodyPartType.Arm, out var first);
            Insert(human, BodyPartType.Leg, out var second);
            Bodies.RemoveOrgan(first);
            Assert.That(Ent.HasComponent<SericultureComponent>(human), Is.True);
            Bodies.RemoveOrgan(second);
            Assert.That(Ent.HasComponent<SericultureComponent>(human), Is.False);
        });
    }

    [Test]
    public async Task FailedOrganStopsWorkingTest()
    {
        await Run(() =>
        {
            var body = Spawn("MobHuman", Pick("WGProducerGland"));
            var gland = Organ(body, "wg_innate_producer");
            var health = Ent.GetComponent<WolfmedOrganComponent>(gland);
            var system = _server.System<OrganHealthSystem>();
            system.SetHealth((gland, health), FixedPoint2.Zero);
            Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.False);
            system.SetHealth((gland, health), health.MaxHealth);
            Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.True);
        });
    }

    #endregion

    #region Producer gland

    /// <summary>Silk holds whoever lies by a wall or is strapped to a bed, until it is gone.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WebUpTest(bool bed)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        var buckles = _server.System<SharedBuckleSystem>();
        var blocker = _server.System<ActionBlockerSystem>();
        EntityUid body = default, target = default, web = default;
        async Task Spin()
        {
            await _server.WaitPost(() => Ent.EventBus.RaiseLocalEvent(body, new WGWebUpActionEvent { Performer = body, Target = target }));
            await pair.RunSeconds(7);
        }

        await _server.WaitPost(() =>
        {
            var maps = _server.System<SharedMapSystem>();
            var grid = Ent.GetComponent<MapGridComponent>(map.Grid);
            var tile = maps.GetTileRef(map.Grid, grid, _at).Tile;
            maps.SetTile(map.Grid, grid, new Vector2i(1, 0), tile);
            maps.SetTile(map.Grid, grid, new Vector2i(0, 1), tile);
            _at = maps.GridTileToLocal(map.Grid, grid, Vector2i.Zero);
            body = Spawn("MobHuman", Pick("WGProducerGland").With("product", "Silk"));
            _server.System<HungerSystem>().SetHunger(body, 150);
            target = Spawn("MobHuman");
            foreach (var mob in new[] { body, target })
            {
                Ent.EnsureComponent<BreathingImmunityComponent>(mob);
                Ent.EnsureComponent<PressureImmunityComponent>(mob);
            }

            if (bed)
                Assert.That(buckles.TryBuckle(target, target, Ent.SpawnAttachedTo("Bed", _at)), Is.True);
            else
                Ent.SpawnAttachedTo("WallSolid", maps.GridTileToLocal(map.Grid, grid, new Vector2i(0, 1)));
        });
        await pair.RunSeconds(1);
        if (!bed)
        {
            await Spin();
            await _server.WaitPost(() =>
            {
                Assert.That(Ent.HasComponent<WGWebbedComponent>(target), Is.False, "They are on their feet.");
                _server.System<StandingStateSystem>().Down(target);
            });
        }

        await Spin();
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.TryGetComponent<WGWebbedComponent>(target, out var webbed), Is.True);
            web = webbed!.Web;
            var buckle = Ent.GetComponent<BuckleComponent>(target);
            Assert.That(buckle.Buckled, Is.True);
            Assert.That(buckle.BuckledTo == web, Is.EqualTo(!bed));
            Assert.That(blocker.CanMove(target), Is.False);
            Assert.That(blocker.CanInteract(target, body), Is.False);
            Assert.That(buckles.TryUnbuckle(target, body), Is.False, "It has to come off first.");
        });

        // Trying to unbuckle them tears it off.
        await pair.RunSeconds(5);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.Deleted(web), Is.True);
            Assert.That(Ent.HasComponent<WGWebbedComponent>(target), Is.False);
            Assert.That(Ent.Deleted(target), Is.False);
            Assert.That(Ent.GetComponent<BuckleComponent>(target).Buckled, Is.EqualTo(bed));
            Assert.That(blocker.CanInteract(target, body), Is.True);
            if (!bed)
                Assert.That(Ent.GetComponent<TransformComponent>(target).Coordinates.TryDistance(Ent, _at, out var off) && off < 0.6f, Is.True, "They are set down by the wall.");

            if (!bed)
                _server.System<StandingStateSystem>().Down(target);

            _server.System<HungerSystem>().SetHunger(body, 150);
        });
        await Spin();
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.HasComponent<WGWebbedComponent>(target), Is.True);
            Assert.That(buckles.TryUnbuckle(target, target), Is.False);
            var doAfter = Ent.GetComponent<DoAfterComponent>(target).DoAfters.Values.Single();
            Assert.That(doAfter.Args.Delay, Is.EqualTo(TimeSpan.FromSeconds(60)));
        });

        // A minute of struggling does it too.
        var held = 0;
        for (; held < 70 && Ent.HasComponent<WGWebbedComponent>(target); held++)
        {
            await pair.RunSeconds(1);
        }

        Assert.That(held, Is.InRange(58, 63));
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.HasComponent<WGWebbedComponent>(target), Is.False);
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A gland for a liquid spins nothing, fills up on food and empties into the container in hand.</summary>
    [TestCase("Milk")]
    [TestCase("Honey")]
    public async Task ProducerGlandFillsContainerTest(string product)
    {
        EntityUid body = default, gland = default, cup = default;
        await Run(() =>
        {
            var spinner = Spawn("MobHuman", Pick("WGProducerGland").With("product", "Silk"));
            Assert.That(Ent.HasComponent<SericultureComponent>(spinner), Is.True);

            body = Spawn("MobHuman", Pick("WGProducerGland").With("product", product));
            gland = Organ(body, "wg_innate_producer");
            Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.False);
            Assert.That(Ent.GetComponent<WGProducerGlandComponent>(gland).ActionEntity, Is.Not.Null);

            cup = Ent.SpawnAttachedTo("Beaker", _at);
            Assert.That(_server.System<SharedHandsSystem>().TryPickupAnyHand(body, cup), Is.True);
            Ent.EventBus.RaiseLocalEvent(gland, new WGFillContainerActionEvent { Performer = body });
        }, async () =>
        {
            await _server.WaitRunTicks((int) (4 * _server.Timing.TickRate));
            await _server.WaitAssertion(() =>
            {
                var solutions = _server.System<SharedSolutionContainerSystem>();
                Assert.That(solutions.TryGetRefillableSolution(cup, out _, out var inCup), Is.True);
                Assert.That(inCup!.GetTotalPrototypeQuantity(product), Is.EqualTo(FixedPoint2.New(30)));
                Assert.That(solutions.TryGetSolution(gland, "product", out _, out var left), Is.True);
                Assert.That(left!.Volume, Is.EqualTo(FixedPoint2.Zero));
                Ent.GetComponent<WGProducerGlandComponent>(gland).NextRefill = TimeSpan.Zero;
            });
            await _server.WaitRunTicks(2);
            await _server.WaitAssertion(() =>
            {
                _server.System<SharedSolutionContainerSystem>().TryGetSolution(gland, "product", out _, out var made);
                Assert.That(made!.GetTotalPrototypeQuantity(product), Is.EqualTo(FixedPoint2.New(2)));
                Bodies.RemoveOrgan(gland);
                Assert.That(Ent.GetComponent<WGProducerGlandComponent>(gland).ActionEntity, Is.Null);
            });
        });
    }

    #endregion

    #region Claws and senses

    /// <summary>Claws hit as a Reptilian's do, go with their hand, and share a hand with a venom gland.</summary>
    [Test]
    public async Task ClawsReplaceTheFistTest()
    {
        await Run(() =>
        {

            var plain = Spawn("MobHuman");
            var lizard = Spawn("MobReptilian");
            var body = Spawn("MobHuman", Pick("WGClaws", WGAugmentSlot.LeftHand), Pick("WGVenomGland", WGAugmentSlot.LeftHand));
            var target = Spawn("MobHuman");
            Assert.That(Damage(plain, "Slash"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Damage(body, "Slash"), Is.EqualTo(Damage(lizard, "Slash")).And.GreaterThan(FixedPoint2.Zero));
            Assert.That(Damage(body, "Blunt"), Is.EqualTo(Damage(lizard, "Blunt")));

            _server.System<InventorySystem>().TryUnequip(body, "gloves", silent: true, force: true);
            var gland = Organ(body, "wg_innate_venom");
            Ready(body, gland);
            Hit(body, target);
            Assert.That(Held(gland), Is.EqualTo(FixedPoint2.New(10)));

            var weapon = Ent.GetComponent<MeleeWeaponComponent>(body);
            var reattach = Sever(Limb(body, BodyPartType.Hand));
            Assert.That(Ent.HasComponent<ClawsComponent>(body), Is.False);
            Assert.That(Damage(body, "Slash"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Damage(body, "Blunt"), Is.EqualTo(Damage(plain, "Blunt")));
            Assert.That(weapon.AttackRate, Is.EqualTo(Ent.GetComponent<MeleeWeaponComponent>(plain).AttackRate));
            reattach();
            Assert.That(Damage(body, "Slash"), Is.EqualTo(Damage(lizard, "Slash")));
        });
    }

    /// <summary>An echo finds creatures nearby, and enough loud shots stop it.</summary>
    [Test]
    public async Task GunfireOverloadsEchoEarsTest()
    {
        await Run(() =>
        {
            var system = _server.System<EchoEarsSystem>();
            var body = Spawn("MobHuman", Pick("WGEchoEars", WGAugmentSlot.Head));
            var ears = Ent.GetComponent<WGEchoEarsComponent>(body);
            Assert.That(ears.ActionEntity, Is.Not.Null);
            Assert.That(system.Listen((body, ears)), Is.Empty);
            var other = Spawn("MobHuman");
            Assert.That(system.Listen((body, ears)), Has.Count.EqualTo(1));

            void Shoot(int shots, bool quiet = false)
            {
                for (var i = 0; i < shots; i++)
                {
                    var shot = new MobGunHeardEvent(other, other, quiet, _at);
                    Ent.EventBus.RaiseEvent(EventSource.Local, ref shot);
                }
            }

            Shoot(30, quiet: true);
            Shoot(11);
            Assert.That(ears.OverloadedUntil, Is.Null);
            Shoot(1);
            Assert.That(ears.OverloadedUntil, Is.Not.Null);
            Assert.That(Ent.HasComponent<DeafComponent>(body), Is.True);
            Assert.That(Ent.GetComponent<BlurryVisionComponent>(body).Magnitude, Is.EqualTo(ears.OverloadBlur));

            Bodies.RemoveOrgan(Organ(body, "wg_innate_echo"));
            Assert.That(Ent.HasComponent<DeafComponent>(body), Is.False);
            Assert.That(Ent.HasComponent<WGEchoEarsComponent>(body), Is.False);
        });
    }

    /// <summary>A client that watches a winged crew member put on a hardsuit has no flight system to land them with.</summary>
    [Test]
    public async Task ClientSeesFlyerSuitUpTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid moth = default;
        await _server.WaitPost(() =>
        {
            moth = Spawn("MobMoth");
            var watcher = Ent.SpawnAttachedTo("MobObserver", _at);
            _server.PlayerMan.SetAttachedEntity(pair.Player!, watcher);
        });
        await pair.RunTicksSync(10);
        await _server.WaitPost(() => Equip(moth, "ClothingOuterHardsuitEngineering", "outerClothing"));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var seen = pair.Client.EntMan.GetEntity(Ent.GetNetEntity(moth));
            Assert.That(pair.Client.System<WingedFlightSystem>().InHardsuit(seen), Is.True);
        });
        await _server.WaitPost(() => Ent.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>A client gets the claws an organ grants, which its own copy of the body starts without.</summary>
    [Test]
    public async Task ClientSeesClawOrganTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        await _server.WaitPost(() =>
        {
            var watcher = Ent.SpawnAttachedTo("MobObserver", _at);
            _server.PlayerMan.SetAttachedEntity(pair.Player!, watcher);
            body = Spawn("MobHuman", Pick("WGClaws", WGAugmentSlot.LeftHand));
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var seen = pair.Client.EntMan.GetEntity(Ent.GetNetEntity(body));
            Assert.That(pair.Client.EntMan.GetComponent<ClawsComponent>(seen).Claws,
                Is.EquivalentTo(Ent.GetComponent<ClawsComponent>(body).Claws));
        });
        await _server.WaitPost(() => Ent.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Sonar replaces the eyes: its owner is blind and can't be flashed, read or recognise anyone, until it is cut out.</summary>
    [TestCase("MobHuman", "WGSonarSight")]
    [TestCase("MobIPC", "WGSonarArray")]
    public async Task SonarSightTest(string mob, string option)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        WGSonarSightComponent sonar = default!;
        await _server.WaitAssertion(() =>
        {
            body = Spawn(mob, Pick(option, WGAugmentSlot.Head));
            sonar = Ent.GetComponent<WGSonarSightComponent>(body);
            var ears = Ent.GetComponent<WGEchoEarsComponent>(body);
            var other = Spawn("MobHuman");
            var someone = _server.ResolveDependency<ILocalizationManager>().GetString("wg-sonar-someone");
            Assert.Multiple(() =>
            {
                Assert.That(ears.Range, Is.EqualTo(14f));
                Assert.That(ears.ActionEntity, Is.Not.Null);
                Assert.That(sonar.SteadyActionEntity, Is.Not.Null);
                Assert.That(Ent.GetComponent<BlindableComponent>(body).IsBlind, Is.True);
                Assert.That(Identity.Name(other, Ent, body), Is.EqualTo(someone));
                Assert.That(Identity.Name(body, Ent, body), Is.Not.EqualTo(someone));
                Assert.That(Opens("Paper"), Is.False);
                Assert.That(Opens("WGPhoto"), Is.False);
                Assert.That(Opens("ComputerShuttle"), Is.True);
            });

            var flash = new FlashAttemptEvent(body, other, null);
            Ent.EventBus.RaiseLocalEvent(body, ref flash);
            Assert.That(flash.Cancelled, Is.True);

            bool Opens(string id)
            {
                var attempt = new UserOpenActivatableUIAttemptEvent(body, Ent.SpawnAttachedTo(id, _at));
                Ent.EventBus.RaiseLocalEvent(body, attempt);
                return !attempt.Cancelled;
            }
        });
        await pair.RunSeconds(1f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(sonar.Air, Is.False, "The test map has no air.");
            Assert.That(_server.System<EchoEarsSystem>().TryClick((body, Ent.GetComponent<WGEchoEarsComponent>(body)), true), Is.False);

            if (option != "WGSonarSight")
                return;

            // Damaged or cut out, it never gives sight back.
            var organ = Organ(body, "eyes");
            var disable = new OrganEnableChangedEvent(false);
            Ent.EventBus.RaiseLocalEvent(organ, ref disable);
            Assert.That(Ent.HasComponent<WGSonarSightComponent>(body), Is.False);
            Bodies.RemoveOrgan(organ);
            Assert.That(Ent.HasComponent<WGEchoEarsComponent>(body), Is.False);
            Assert.That(Ent.GetComponent<BlindableComponent>(body).IsBlind, Is.True);
        });
        await _server.WaitPost(() => Ent.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>With night vision on, night eyes stand a dim light, are nearly blind and shoot wide under lamps, and sunglasses stop it.</summary>
    [TestCase("ClothingEyesGlassesSunglasses", true)]
    [TestCase("WGMeridianClothingGlassesOsi", false)]
    public async Task LightBlursNightEyesTest(string sunglasses, bool stopsFlashes)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        WGLightBlindEyesComponent eyes = default!;
        await _server.WaitPost(() =>
        {
            body = Spawn("MobHuman", Pick("WGNightEyes", WGAugmentSlot.Head));
            eyes = Ent.GetComponent<WGLightBlindEyesComponent>(body);
            _server.System<NightVisionSystem>().SetEnabled(body, true);
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(eyes.Glare, Is.Zero, "It is dark.");
            var system = _server.System<LightBlindEyesSystem>();
            Assert.That(system.GlareAt((body, eyes), 0.25f), Is.Zero);
            Assert.That(system.GlareAt((body, eyes), 1.2f), Is.Zero, "An ordinary room doesn't glare.");
            Assert.That(system.GlareAt((body, eyes), 2.2f), Is.InRange(0.7f, 0.9f));
            Assert.That(eyes.Settled, Is.False, "The light they start in goes without a word.");
            SpawnLamps();
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(eyes.Glare, Is.EqualTo(1f));
            Assert.That(Ent.GetComponent<BlurryVisionComponent>(body).Magnitude, Is.EqualTo(eyes.MaxBlur));

            var gun = Ent.SpawnAttachedTo("WeaponPistolMk58", _at);
            var before = Ent.GetComponent<GunComponent>(gun).MaxAngleModified;
            Assert.That(_server.System<SharedHandsSystem>().TryPickupAnyHand(body, gun), Is.True);
            _server.System<GlareAimSystem>().RefreshGun(body);
            Assert.That(Ent.GetComponent<GunComponent>(gun).MaxAngleModified.Theta, Is.GreaterThan(before.Theta));
            Equip(body, sunglasses, "eyes");
            Assert.That(_server.System<ShadedEyesSystem>().IsShaded(body), Is.EqualTo(stopsFlashes), "Other checks count only what stops flashes.");
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(eyes.Glare, Is.Zero, "Sunglasses shade them.");

            // They stop the night vision too, whichever comes first.
            var vision = Ent.GetComponent<NightVisionComponent>(body);
            var action = _server.System<SharedActionsSystem>().GetActions(body).Single(owned => owned.Id == vision.ActionEntity);
            void Toggle() => Ent.EventBus.RaiseEvent(EventSource.Local, new ToggleNightVisionEvent { Performer = body, Action = action });
            Toggle();
            Assert.That(vision.Enabled, Is.False);
            _server.System<InventorySystem>().TryUnequip(body, "eyes", silent: true, force: true);
            Toggle();
            Assert.That(vision.Enabled, Is.True);
            Equip(body, sunglasses, "eyes");
            Assert.That(vision.Enabled, Is.False);
            Toggle();
            Assert.That(vision.Enabled, Is.False, "It can't be turned on through them.");
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() => Assert.That(eyes.Settled, Is.True));
        await _server.WaitPost(() => Ent.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Strong lamps don't glare or blur while night vision is off, and do once it is on.</summary>
    [TestCase("MobHuman", "WGNightEyes")]
    [TestCase("MobIPC", "WGLowLightOptics")]
    public async Task NoGlareWithNightVisionOffTest(string mob, string option)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        WGLightBlindEyesComponent eyes = default!;
        await _server.WaitPost(() =>
        {
            body = Spawn(mob, Pick(option, WGAugmentSlot.Head));
            eyes = Ent.GetComponent<WGLightBlindEyesComponent>(body);
            SpawnLamps();
        });
        float Blur() => Ent.TryGetComponent<BlurryVisionComponent>(body, out var blurry) ? blurry.Magnitude : 0f;

        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.GetComponent<NightVisionComponent>(body).Enabled, Is.False);
            Assert.That(eyes.Glare, Is.Zero, "Night vision has not been turned on.");
            Assert.That(Blur(), Is.Zero);
            _server.System<NightVisionSystem>().SetEnabled(body, true);
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(eyes.Glare, Is.EqualTo(1f));
            Assert.That(Blur(), Is.EqualTo(eyes.MaxBlur));
            _server.System<NightVisionSystem>().SetEnabled(body, false);
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(eyes.Glare, Is.Zero, "Night vision was turned off.");
            Assert.That(Blur(), Is.Zero);
        });
        await _server.WaitPost(() => Ent.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Two lamps strong enough to blind night eyes.</summary>
    private void SpawnLamps()
    {
        var lights = _server.System<SharedPointLightSystem>();
        for (var i = 0; i < 2; i++)
        {
            var lamp = Ent.SpawnAttachedTo(null, _at);
            var light = lights.EnsureLight(lamp);
            lights.SetRadius(lamp, 10, light);
            lights.SetEnergy(lamp, 4, light);
            lights.SetEnabled(lamp, true, light);
        }
    }

    /// <summary>A spleen's damage buff goes in beside a trait's, and leaves it there.</summary>
    [Test]
    public async Task SpleenJoinsOtherBuffsTest()
    {
        await Run(() =>
        {
            var body = Ent.SpawnAttachedTo("MobHuman", _at);
            var trait = new DamageProtectionBuffComponent();
            trait.Modifiers["other"] = new();
            Ent.AddComponent(body, trait);
            Load(body, "Human", Pick("WGRadSpleen"), Pick("WGStrongLiver"));
            float Radiation() => Ent.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault("Radiation").Float();
            void Irradiate() => _server.System<DamageableSystem>().TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Radiation"] = 10 } });

            Assert.That(Ent.GetComponent<DamageProtectionBuffComponent>(body).Modifiers.Keys, Is.EquivalentTo(new[] { "other", "spleen" }));
            Assert.That(Ent.HasComponent<AlcoholToleranceComponent>(body), Is.True);
            Irradiate();
            Assert.That(Radiation(), Is.Zero);

            Bodies.RemoveOrgan(Organ(body, "wg_innate_spleen"));
            Bodies.RemoveOrgan(Organ(body, "liver"));
            Assert.That(Ent.GetComponent<DamageProtectionBuffComponent>(body).Modifiers.Keys, Is.EquivalentTo(new[] { "other" }));
            Assert.That(Ent.HasComponent<AlcoholToleranceComponent>(body), Is.False);
            Irradiate();
            Assert.That(Radiation(), Is.GreaterThan(0));
        });
    }

    #endregion

    #region Modules

    /// <summary>Every module works in a chassis, and its adult organs go in without the mechanic's panel telling.</summary>
    [TestCase("MobIPC", "pump", "WGMovedPump")]
    [TestCase("MobSynth", "heart", "WGMovedHeart")]
    public async Task ModulesWorkInAChassisTest(string mob, string pump, string moved)
    {
        await Run(() =>
        {
            // Adult organs aren't built without these.
            var switches = new[] { WolfgateCVars.IntimacyNsfwEnabled, WolfgateCVars.AnatomyEnabled, WolfgateCVars.IntimacyEnabled };
            var before = switches.Select(_server.CfgMan.GetCVar).ToArray();
            foreach (var flag in switches)
                _server.CfgMan.SetCVar(flag, true);

            var body = Spawn(mob,
                Pick("WGLowLightOptics", WGAugmentSlot.Head), Pick("WGSonar", WGAugmentSlot.Head), Pick("WGRepairNanites", WGAugmentSlot.LeftLeg),
                Pick("WGRadShielding"), Pick("WGInjector", WGAugmentSlot.RightHand), Pick("WGThreadSpinner", WGAugmentSlot.LeftArm),
                Pick("WGTalons", WGAugmentSlot.RightHand), Pick("WGWingActuators"), Pick(moved, WGAugmentSlot.RightLeg), Pick("WGPheromoneGland"));
            for (var i = 0; i < switches.Length; i++)
                _server.CfgMan.SetCVar(switches[i], before[i]);

            _server.System<WolfmedShutdownSystem>().Refresh(body);
            Assert.Multiple(() =>
            {
                Assert.That(Ent.HasComponent<NightVisionComponent>(body), Is.True);
                Assert.That(Ent.HasComponent<WGLightBlindEyesComponent>(body), Is.True);
                Assert.That(Ent.HasComponent<WGEchoEarsComponent>(body), Is.True);
                Assert.That(Ent.HasComponent<PlateletFactoriesComponent>(body), Is.True);
                Assert.That(Ent.HasComponent<SericultureComponent>(body), Is.True);
                Assert.That(Ent.HasComponent<CEControllableFlightComponent>(body), Is.True);
                Assert.That(Damage(body, "Slash"), Is.EqualTo(FixedPoint2.New(11)));
                Assert.That(PartOf(Organ(body, pump)), Is.EqualTo(BodyPartType.Leg));
                Assert.That(Ent.HasComponent<WolfmedShutdownComponent>(body), Is.False, "The pump runs from the leg.");
                Assert.That(_server.System<WGRadCollectorSystem>().Shielded(body, 10), Is.EqualTo(5).Within(0.1));
                Assert.That(Organs(body, "wg_innate_musk"), Has.Count.EqualTo(1));
                Assert.That(Ent.GetComponent<WolfmedOrganComponent>(Organ(body, "wg_innate_musk")).DestructionWound?.Id, Is.EqualTo("IpcMechanicalDamageWound"));

                var listed = _server.System<WGChassisPanelSystem>().BuildState(body).Organs.Select(organ => organ.Slot).ToList();
                Assert.That(listed, Has.Member("wg_innate_sonar"));
                Assert.That(listed, Has.No.Member("wg_innate_musk"));
                Assert.That(_server.System<WGChassisBaySystem>().GetComponents(body), Has.No.Member(Organ(body, "wg_innate_musk")));
            });

            var gland = Organ(body, "wg_innate_injector");
            Ready(body, gland);
            Assert.That(IsReady(gland), Is.True);
        });
    }

    /// <summary>A glow has the picked colour, dims on request but not for the badly hurt, and goes with its organ.</summary>
    [TestCase("MobHuman", "WGGlowSkin", "wg_innate_glow")]
    [TestCase("MobIPC", "WGGlowStrips", "wg_innate_strips")]
    public async Task GlowTest(string mob, string option, string slot)
    {
        await Run(() =>
        {
            var body = Spawn(mob, Pick(option).With("glow", "Red"));
            var organ = Organ(body, slot);
            var glow = Ent.GetComponent<WGGlowOrganComponent>(organ);
            var light = glow.LightEntity!.Value;
            var lamps = _server.System<SharedPointLightSystem>();
            Assert.That(lamps.TryGetLight(light, out var lamp), Is.True);
            Assert.That(lamp!.Color, Is.EqualTo(glow.Colours["Red"]));
            Assert.That(lamp.Enabled, Is.True);

            void Toggle() => Ent.EventBus.RaiseLocalEvent(organ, new WGToggleGlowActionEvent { Performer = body });
            Toggle();
            Assert.That(lamp.Enabled, Is.False);
            Toggle();
            _server.System<DamageableSystem>().TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 60 } }, true);
            Toggle();
            Assert.That(lamp.Enabled, Is.True, "It gives away the hurt.");

            Bodies.RemoveOrgan(organ);
            Assert.That(glow.LightEntity, Is.Null);
        });
    }

    /// <summary>The injector fills up and the spinner spins on the power cell, and neither does without.</summary>
    [Test]
    public async Task ModulesRunOnTheCellTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        EntityUid gland = default;
        Entity<BatteryComponent> cell = default;
        var battery = _server.System<BatterySystem>();
        SericultureDoAfterEvent Spin()
        {
            var args = new SericultureDoAfterEvent();
            args.DoAfter = new Content.Shared.DoAfter.DoAfter(0, new DoAfterArgs(Ent, body, 2, args, body), TimeSpan.Zero);
            Ent.EventBus.RaiseLocalEvent(body, args);
            return args;
        }

        void Refill()
        {
            _server.System<SharedSolutionContainerSystem>().TryGetSolution(gland, "venom", out var solution, out _);
            _server.System<SharedSolutionContainerSystem>().RemoveAllSolution(solution!.Value);
            Ent.GetComponent<WGStrikeGlandComponent>(gland).NextRefill = TimeSpan.Zero;
        }

        await _server.WaitAssertion(() =>
        {
            body = Spawn("MobIPC", Pick("WGInjector"), Pick("WGThreadSpinner"));
            gland = Organ(body, "wg_innate_injector");
            Assert.That(_server.System<WGChassisPanelSystem>().TryGetCell(body, out var found), Is.True);
            cell = found!.Value;
            var before = cell.Comp.CurrentCharge;
            Assert.That(Spin().Repeat, Is.True);
            Assert.That(before - cell.Comp.CurrentCharge, Is.EqualTo(20).Within(0.1));
            Refill();
        });
        await pair.RunTicksSync(5);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Held(gland), Is.EqualTo(FixedPoint2.New(1)));
            battery.SetCharge(cell, 0, cell.Comp);
            Assert.That(Spin().Repeat, Is.False);
            Refill();
        });
        await pair.RunTicksSync(5);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Held(gland), Is.EqualTo(FixedPoint2.Zero));
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A module comes out of one chassis bay and goes in another that was made without a place for it.</summary>
    [Test]
    public async Task ModulesChangeChassisTest()
    {
        await Run(() =>
        {
            var bays = _server.System<WGChassisBaySystem>();
            Entity<WGChassisComponent> Open(EntityUid body)
            {
                var chassis = Ent.EnsureComponent<WGChassisComponent>(body);
                bays.SetBay((body, chassis), true);
                return (body, chassis);
            }

            var from = Open(Spawn("MobIPC", Pick("WGRepairNanites", WGAugmentSlot.LeftArm)));
            var to = Open(Spawn("MobIPC"));
            var hive = Organ(from, "wg_innate_nanites");
            Assert.That(bays.TryPull(from, hive, from), Is.True);
            Assert.That(Ent.HasComponent<PlateletFactoriesComponent>(from), Is.False);
            Assert.That(bays.TryInstall(to, hive, to), Is.True);
            Assert.That(PartOf(hive), Is.EqualTo(BodyPartType.Torso));
            Assert.That(Ent.HasComponent<PlateletFactoriesComponent>(to), Is.True);

            var gland = Ent.SpawnAttachedTo("WGOrganProducerGland", _at);
            Assert.That(bays.TryInstall(to, gland, to), Is.False, "Flesh doesn't go in a chassis.");
        });
    }

    /// <summary>A damaged module is repaired in its chassis and a failed gland in its body, each by its own surgery.</summary>
    [TestCase("MobIPC", "WGRepairNanites", "WGSurgeryRepairModules", "WGSurgeryHealAddedOrgans", 0.5f)]
    [TestCase("MobHuman", "WGVenomGland", "WGSurgeryHealAddedOrgans", "WGSurgeryRepairModules", 1f)]
    public async Task AddedOrgansAreMendedTest(string mob, string option, string listed, string hidden, float harm)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        Entity<WolfmedOrganComponent> organ = new(default, default!);
        await _server.WaitAssertion(() =>
        {
            body = Spawn(mob, Pick(option, WGAugmentSlot.LeftArm));
            var uid = Bodies.GetBodyOrgans(body).Single(found => InnateOrganRules.IsAdded(found.Component.SlotId)).Id;
            organ = (uid, Ent.GetComponent<WolfmedOrganComponent>(uid));
            Assert.That(Valid(listed), Is.False, "It is whole.");
            _server.System<OrganHealthSystem>().ChangeHealth(organ, -organ.Comp.MaxHealth * harm);
        });
        await pair.RunSeconds(1.5f);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Valid(listed), Is.True);
            Assert.That(Valid(hidden), Is.False);
            var step = _server.System<SurgerySystem>().GetSingleton(listed.Replace("WGSurgery", "WGSurgeryStep"))!.Value;
            var user = Ent.SpawnAttachedTo("MobHuman", _at);
            Assert.That(Done(step), Is.False);
            for (var i = 0; i < 10 && organ.Comp.Health < organ.Comp.MaxHealth; i++)
            {
                var ev = new SurgeryStepEvent(user, body, Part(), new List<EntityUid>(), step);
                Ent.EventBus.RaiseLocalEvent(step, ref ev);
            }

            Assert.That(organ.Comp.Health, Is.EqualTo(organ.Comp.MaxHealth));
            Assert.That(Done(step), Is.True);
            Assert.That(Ent.HasComponent<WolfmedOrganFailedComponent>(organ), Is.False);
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();

        EntityUid Part() => Ent.GetComponent<TransformComponent>(organ).ParentUid;

        bool Valid(string surgery) => _server.System<SurgerySystem>().WolfmedSurgeryValid(body, Part(), surgery);

        bool Done(EntityUid step)
        {
            var check = new SurgeryStepCompleteCheckEvent(body, Part(), EntityUid.Invalid);
            Ent.EventBus.RaiseLocalEvent(step, ref check);
            return !check.Cancelled;
        }
    }

    /// <summary>A module that is out of a body is welded whole.</summary>
    [Test]
    public async Task LooseModuleIsWeldedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        Entity<WolfmedOrganComponent> hive = new(default, default!);
        await _server.WaitAssertion(() =>
        {
            var user = Ent.SpawnAttachedTo("MobHuman", _at);
            var uid = Ent.SpawnAttachedTo("WGOrganRepairNanites", _at);
            hive = (uid, Ent.GetComponent<WolfmedOrganComponent>(uid));
            _server.System<OrganHealthSystem>().ChangeHealth(hive, -4);
            var welder = Ent.SpawnAttachedTo("WelderExperimental", _at);
            Assert.That(_server.System<SharedHandsSystem>().TryPickupAnyHand(user, welder), Is.True);
            Assert.That(_server.System<ItemToggleSystem>().TryActivate(welder, user), Is.True);
            var use = new InteractUsingEvent(user, welder, hive, _at);
            Ent.EventBus.RaiseLocalEvent(hive.Owner, use);
            Assert.That(use.Handled, Is.True);
        });
        await pair.RunSeconds(5);
        await _server.WaitAssertion(() =>
        {
            Assert.That(hive.Comp.Health, Is.EqualTo(hive.Comp.MaxHealth));
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    #endregion

    #region Strikes

    /// <summary>A gland in a tail that is only drawn doesn't sting while a Reptilian has dropped that tail.</summary>
    [Test]
    public async Task DroppedTailDoesNotStingTest()
    {
        await Run(() =>
        {
            var strikes = _server.System<StrikeGlandSystem>();
            var body = Spawn("MobReptilian", Pick("WGVenomGland"));
            _server.System<HumanoidAppearanceSystem>().AddMarking(body, "LizardTailSmooth");
            var gland = Organ(body, "wg_innate_venom");
            Assert.That(strikes.Strike(gland, body), Is.EqualTo(WGStrike.Sting));

            Ent.AddComponent<WGTailGoneComponent>(body);
            Assert.That(strikes.Strike(gland, body), Is.EqualTo(WGStrike.Skin));
        });
    }

    /// <summary>Each part strikes its own way, and what covers it stops it.</summary>
    [TestCase(WGAugmentSlot.Head, WGStrike.Bite, "ClothingMaskGas", "mask")]
    [TestCase(WGAugmentSlot.LeftHand, WGStrike.Claw, "ClothingHandsGlovesColorBlack", "gloves")]
    [TestCase(WGAugmentSlot.RightFoot, WGStrike.Kick, "ClothingShoesColorBlack", "shoes")]
    [TestCase(WGAugmentSlot.Chest, WGStrike.Skin, "ClothingOuterCoatLab", "outerClothing")]
    public async Task ClothingBlocksStrikesTest(WGAugmentSlot host, WGStrike strike, string item, string slot)
    {
        await Run(() =>
        {
            var strikes = _server.System<StrikeGlandSystem>();
            var body = Spawn("MobHuman", Pick("WGVenomGland", host));
            var target = Spawn("MobHuman");
            var gland = Organ(body, "wg_innate_venom");
            Assert.That(strikes.Strike(gland, body), Is.EqualTo(strike));

            var inventory = _server.System<InventorySystem>();
            inventory.TryUnequip(body, slot, silent: true, force: true);
            Assert.That(strikes.IsBlocked(body, strike), Is.False);
            Ready(body, gland);
            Assert.That(IsReady(gland), Is.True);

            // Covered up after readying it, it stays in the gland.
            Equip(body, item, slot);
            Assert.That(strikes.IsBlocked(body, strike), Is.True);
            Strike();
            Assert.That(Held(gland), Is.EqualTo(FixedPoint2.New(15)));

            inventory.TryUnequip(body, slot, silent: true, force: true);
            Strike();
            Assert.That(Held(gland), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(IsReady(gland), Is.False, "One strike each time.");

            void Strike()
            {
                if (strike == WGStrike.Skin)
                    Ent.EventBus.RaiseLocalEvent(body, new AttackedEvent(target, target, _at));
                else
                    Hit(body, target);
            }
        });
    }

    [Test]
    public async Task VenomIsInjectedOnceTest()
    {
        await Run(() =>
        {
            var solutions = _server.System<SharedSolutionContainerSystem>();
            var body = Spawn("MobHuman", Pick("WGVenomGland", WGAugmentSlot.LeftHand));
            var target = Spawn("MobHuman");
            var gland = Organ(body, "wg_innate_venom");
            FixedPoint2 Venom()
            {
                Assert.That(solutions.TryGetSolution(target, "chemicals", out _, out var blood), Is.True);
                return blood!.GetTotalPrototypeQuantity("WGVenomSlow");
            }

            Hit(body, target);
            Assert.That(Venom(), Is.EqualTo(FixedPoint2.Zero), "Nothing was readied.");
            Ready(body, gland);
            Hit(body);
            Assert.That(IsReady(gland), Is.True, "A miss keeps it.");
            Hit(body, target);
            Assert.That(Venom(), Is.EqualTo(FixedPoint2.New(5)));
            Hit(body, target);
            Assert.That(Venom(), Is.EqualTo(FixedPoint2.New(5)));

            // Armour against poison stops it and wastes nothing.
            Equip(target, "ClothingOuterBioGeneral", "outerClothing");
            Ready(body, gland);
            Hit(body, target);
            Assert.That(Held(gland), Is.EqualTo(FixedPoint2.New(10)));
        });
    }

    /// <summary>Each venom does what it says to whoever is struck, and a full gland of none knocks them out.</summary>
    [TestCase("WGVenomSlow")]
    [TestCase("WGVenomNumb")]
    [TestCase("WGVenomCramp")]
    [TestCase("WGVenomDream")]
    [TestCase("WGVenomHush")]
    public async Task VenomsTest(string venom)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid target = default;
        await _server.WaitPost(() =>
        {
            var body = Spawn("MobHuman", Pick("WGVenomGland", WGAugmentSlot.LeftHand).With("venom", venom));
            target = Spawn("MobHuman");
            for (var i = 0; i < 3; i++)
            {
                Ready(body, Organ(body, "wg_innate_venom"));
                Hit(body, target);
            }
        });
        await pair.RunSeconds(10);
        await _server.WaitAssertion(() =>
        {
            var poison = Ent.GetComponent<DamageableComponent>(target).Damage.DamageDict.GetValueOrDefault("Poison");
            Assert.Multiple(() =>
            {
                Assert.That(poison > 0, Is.EqualTo(venom == "WGVenomSlow"));
                Assert.That(Ent.HasComponent<MovespeedModifierMetabolismComponent>(target), Is.EqualTo(venom == "WGVenomNumb"));
                Assert.That(_server.System<StaminaSystem>().GetStaminaDamage(target) > 0, Is.EqualTo(venom == "WGVenomCramp"));
                Assert.That(Ent.HasComponent<SeeingRainbowsComponent>(target), Is.EqualTo(venom == "WGVenomDream"));
                Assert.That(Ent.HasComponent<MutedComponent>(target), Is.EqualTo(venom == "WGVenomHush"));
            });
        });
        await pair.RunSeconds(venom == "WGVenomCramp" ? 55 : 0);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.GetComponent<StaminaComponent>(target).Critical, Is.False);
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>One strike of dream venom holds its status long enough for the screen effect, which stays hidden up to 10 seconds.</summary>
    [Test]
    public async Task DreamVenomShowsTest()
    {
        EntityUid target = default;
        await Run(() =>
        {
            var body = Spawn("MobHuman", Pick("WGVenomGland", WGAugmentSlot.LeftHand).With("venom", "WGVenomDream"));
            target = Spawn("MobHuman");
            Ready(body, Organ(body, "wg_innate_venom"));
            Hit(body, target);
        }, async () =>
        {
            await _server.WaitRunTicks(_server.Timing.TickRate * 10);
            await _server.WaitAssertion(() =>
            {
                Assert.That(_server.System<StatusEffectsSystem>().TryGetTime(target, "SeeingRainbows", out var time), Is.True);
                var (start, end) = time!.Value;
                Assert.That((end - start).TotalSeconds, Is.EqualTo(100).Within(5), "20 seconds for each unit, started once.");
                Assert.That((end - _server.Timing.CurTime).TotalSeconds, Is.InRange(80, 95), "It runs down.");
            });
        });
    }

    /// <summary>A tumor picked for a heart makes a hemophage, and picking another heart leaves no trace of it.</summary>
    [Test]
    public async Task TumorComesAndGoesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        string liver = default!;
        await _server.WaitPost(() =>
        {
            body = Spawn("MobHuman");
            liver = Ent.GetComponent<MetaDataComponent>(Organ(body, "liver")).EntityName;
            Load(body, "Human", Pick("WGHemophageTumor").With("diet", "Masquerade"));
        });
        await pair.RunSeconds(1);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.GetComponent<WGHemophageComponent>(body).Masquerade, Is.True);
            Assert.That(Ent.HasComponent<WGHemophageDrainerComponent>(body), Is.True);
            Assert.That(Ent.HasComponent<HungerComponent>(body), Is.False);
            Load(body, "Human");
        });
        await pair.RunSeconds(1);
        await _server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Ent.HasComponent<WGHemophageComponent>(body), Is.False);
                Assert.That(Ent.HasComponent<WGHemophageDrainerComponent>(body), Is.False);
                Assert.That(Ent.HasComponent<HungerComponent>(body), Is.True);
                Assert.That(Ent.HasComponent<WGTumorCorruptedComponent>(Organ(body, "liver")), Is.False);
                Assert.That(Ent.GetComponent<MetaDataComponent>(Organ(body, "liver")).EntityName, Is.EqualTo(liver));
                Assert.That(Ent.GetComponent<MetaDataComponent>(Organ(body, "heart")).EntityPrototype!.ID, Is.EqualTo("OrganHumanHeart"));
            });
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Every part a gland can go in can hurt it.</summary>
    [Test]
    public async Task EveryHostCanBeHurtTest()
    {
        await Run(() =>
        {
            var used = _server.ProtoMan.EnumeratePrototypes<BodyPartProfilePrototype>()
                .Where(profile => profile.ID is "OrganicBodyPartProfile" or "SlimeBodyPartProfile" or "PlantBodyPartProfile")
                .ToList();
            Assert.That(used, Has.Count.EqualTo(3));
            Assert.Multiple(() =>
            {
                foreach (var profile in used)
                {
                    foreach (var part in new[] { BodyPartType.Head, BodyPartType.Torso, BodyPartType.Arm, BodyPartType.Hand, BodyPartType.Leg,
                                 BodyPartType.Foot, BodyPartType.Tail, BodyPartType.Segment })
                    {
                        Assert.That(profile.OrganDamage?.Chances.GetValueOrDefault(part) > 0, Is.True, $"{profile.ID}: {part}");
                    }
                }
            });
        });
    }

    #endregion

    #region Flight

    [TestCase("MobMoth")]
    [TestCase("MobHarpy")]
    [TestCase("MobAvali")]
    public async Task HardsuitGroundsFlyersTest(string mob)
    {
        await Run(() =>
        {
            var flight = _server.System<CESharedZFlightSystem>();
            var body = Ent.SpawnAttachedTo(mob, _at);
            Assert.That(flight.TryActivateFlight(body), Is.True, "It flies by nature.");
            Equip(body, "ClothingOuterHardsuitEngineering", "outerClothing");
            Assert.That(Ent.GetComponent<CEZFlyerComponent>(body).Active, Is.False, "A hardsuit put on in the air lands it.");
            Assert.That(flight.TryActivateFlight(body), Is.False);
            _server.System<InventorySystem>().TryUnequip(body, "outerClothing", silent: true, force: true);
            Assert.That(flight.TryActivateFlight(body), Is.True);
        });
    }

    /// <summary>Whatever is made as a hardsuit counts as one.</summary>
    [Test]
    public async Task HardsuitsAreTaggedTest()
    {
        await Run(() =>
        {
            var proto = _server.ProtoMan;
            var untagged = proto.EnumeratePrototypes<EntityPrototype>()
                .Where(entity => !entity.Abstract
                                 && proto.EnumerateParents<EntityPrototype>(entity.ID).Any(parent => parent?.ID == "ClothingOuterHardsuitBase")
                                 && !(entity.TryComp<TagComponent>(out var tags, Ent.ComponentFactory) && _server.System<TagSystem>().HasTag(tags, "Hardsuit")))
                .Select(entity => entity.ID)
                .ToList();
            Assert.That(untagged, Is.Empty);
        });
    }

    /// <summary>Picked muscles need wings that show, and whoever loses the muscles in the air comes down.</summary>
    [Test]
    public async Task FlightMusclesNeedWingsTest()
    {
        await Run(() =>
        {
            var flight = _server.System<CESharedZFlightSystem>();
            var gravity = _server.System<SharedGravitySystem>();
            var body = Spawn("MobHuman", Pick("WGFlightMuscles"));
            var grounded = gravity.IsWeightless(body);
            Assert.That(flight.TryActivateFlight(body), Is.False, "A human has no wings.");

            _server.System<HumanoidAppearanceSystem>().AddMarking(body, "BatWingsBubber", Robust.Shared.Maths.Color.White, forced: true);
            Assert.That(flight.TryActivateFlight(body), Is.True);
            Assert.That(Bodies.RemoveOrgan(Organ(body, "wg_innate_flight")), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(Ent.HasComponent<CEZFlyerComponent>(body), Is.False);
                Assert.That(Ent.HasComponent<CEControllableFlightComponent>(body), Is.False);
                Assert.That(gravity.IsWeightless(body), Is.EqualTo(grounded), "It isn't left floating.");
            });
        });
    }

    #endregion

    #region Moved organs and surgery

    /// <summary>A heart in a limb keeps the body alive, stops when the limb comes off, and beats again once it is back on.</summary>
    [TestCase(WGAugmentSlot.LeftArm, BodyPartType.Arm)]
    [TestCase(WGAugmentSlot.LeftFoot, BodyPartType.Foot)]
    public async Task HeartInAnArmTest(WGAugmentSlot slot, BodyPartType type)
    {
        await using var pair = await PoolManager.GetServerClient();
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        EntityUid body = default;
        Action attach = default!;
        await _server.WaitAssertion(() =>
        {
            body = Spawn("MobHuman", Pick("WGMovedHeart", slot));
            Assert.That(PartOf(Organ(body, "heart")), Is.EqualTo(type));
        });
        await pair.RunSeconds(5);
        await _server.WaitAssertion(() =>
        {
            Assert.That(_server.System<MobStateSystem>().IsAlive(body), Is.True);
            attach = Sever(Limb(body, type));
            Assert.That(Organs(body, "heart"), Is.Empty);
        });
        await pair.RunSeconds(5);
        await _server.WaitAssertion(() =>
        {
            Assert.That(_server.System<MobStateSystem>().IsAlive(body), Is.False, "Nobody stands without a heart.");
            Assert.That(_server.System<MobStateSystem>().IsDead(body), Is.False, "There is time to put it back.");
            Assert.That(Ent.HasComponent<WolfmedCardiacArrestComponent>(body), Is.True);
            attach();
        });
        await pair.RunSeconds(2);
        await _server.WaitAssertion(() =>
        {
            Assert.That(Ent.HasComponent<WolfmedCardiacArrestComponent>(body), Is.False, "It beats again.");
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An organ that comes off with a part of a custom body is gone, and isn't grown again elsewhere.</summary>
    [TestCase(WGAugmentSlot.Head, BodyPartType.Head)]
    [TestCase(WGAugmentSlot.LeftArm, BodyPartType.Arm)]
    public async Task CustomBodyLosesOrgansTest(WGAugmentSlot slot, BodyPartType type)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        _server = pair.Server;
        var map = await pair.CreateTestMap();
        _at = map.GridCoords;
        BodyRigData rig = default!;
        await pair.Client.WaitPost(() => rig = pair.Client.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!.Clone());
        await _server.WaitAssertion(() =>
        {
            var body = Spawn("MobHuman", Pick("WGMovedStomach", slot));
            var humanoid = Ent.GetComponent<HumanoidAppearanceComponent>(body);
            humanoid.BodyRig = BodyRigSystem.Hash(rig);
            _server.System<BodyRigSystem>().FitLimbs(body, humanoid.BodyRig, rig);
            var stomach = Organ(body, "stomach");
            Assert.That(PartOf(stomach), Is.EqualTo(type));

            Sever(Bodies.GetBodyChildrenOfType(body, type).First(part => part.Id == Ent.GetComponent<TransformComponent>(stomach).ParentUid).Id);
            Assert.That(Organs(body, "stomach"), Is.Empty);
            Load(body, "Human", Pick("WGMovedStomach", slot));
            Assert.That(Organs(body, "stomach"), Is.Empty, "Loading the profile again gives it back.");
            Ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A surgeon can take a gland out of any part, and make room for one in a body without.</summary>
    [Test]
    public async Task SurgeriesReachOrgansTest()
    {
        await Run(() =>
        {
            var surgery = _server.System<SharedSurgerySystem>();
            bool Valid(EntityUid body, BodyPartType limb, string id) => surgery.WolfmedSurgeryValid(body, Limb(body, limb), id);

            var body = Spawn("MobHuman", Pick("WGVenomGland", WGAugmentSlot.LeftArm), Pick("WGMovedLiver", WGAugmentSlot.LeftLeg));
            Assert.Multiple(() =>
            {
                Assert.That(Valid(body, BodyPartType.Arm, "WGSurgeryRemoveVenomGland"), Is.True);
                Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryRemoveVenomGland"), Is.False);
                Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryRemoveMovedLiver"), Is.True);
                Assert.That(Valid(body, BodyPartType.Arm, "WGSurgeryRemoveMovedLiver"), Is.False);
                Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryMakeOrganRoom"), Is.True);
            });

            Bodies.RemoveOrgan(Organ(body, "wg_innate_venom"));
            Bodies.RemoveOrgan(Organ(body, "liver"));
            Assert.Multiple(() =>
            {
                Assert.That(Valid(body, BodyPartType.Arm, "WGSurgeryInsertVenomGland"), Is.True);
                Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryInsertVenomGland"), Is.False, "There is no room yet.");
                Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryInsertMovedLiver"), Is.True);
            });

            var leg = Limb(body, BodyPartType.Leg);
            var step = Ent.SpawnAttachedTo("WGSurgeryStepMakeOrganRoom", _at);
            var ev = new SurgeryStepEvent(body, body, leg, new List<EntityUid>(), step);
            Ent.EventBus.RaiseLocalEvent(step, ref ev);
            Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryInsertVenomGland"), Is.True);
            Assert.That(Valid(body, BodyPartType.Leg, "WGSurgeryMakeOrganRoom"), Is.False);
        });
    }

    #endregion
}
