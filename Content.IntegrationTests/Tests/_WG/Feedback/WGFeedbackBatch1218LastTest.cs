#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Biotype;
using Content.Server._WG.Lathe;
using Content.Server._WG.PlanetNpcGear;
using Content.Server.Chat.Systems;
using Content.Server.Construction;
using Content.Server.Kitchen.Components;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Lathe;
using Content.Shared.Atmos;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Kitchen;
using Content.Shared.Stacks;
using Content.Shared.Temperature.Components;
using Robust.Server.Containers;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Player reports from the afternoon 2026-12-18 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1218LastTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestBareSurgeryStep
  categories: [ HideSpawnMenu ]
  components:
  - type: SurgeryStep
";

    /// <summary>Report 2431: the grinder uses no more of a big stack than its beaker has room for.</summary>
    [Test]
    public async Task GrinderLosesNoIngot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid beaker = default;
        EntityUid ingots = default;

        await server.WaitAssertion(() =>
        {
            var grinder = em.SpawnAttachedTo("KitchenReagentGrinder", map.GridCoords);
            beaker = em.SpawnAttachedTo("Beaker", map.GridCoords);
            ingots = em.SpawnAttachedTo("IngotSilver", map.GridCoords);
            server.System<SharedStackSystem>().SetCount(ingots, 100);
            Assert.That(em.GetComponent<StackComponent>(ingots).Count, Is.EqualTo(100));

            var containers = server.System<ContainerSystem>();
            Assert.That(server.System<ItemSlotsSystem>().TryInsert(grinder, SharedReagentGrinder.BeakerSlotId, beaker, null), Is.True);
            Assert.That(containers.Insert(ingots, containers.EnsureContainer<Container>(grinder, SharedReagentGrinder.InputContainerId)), Is.True);
            // A finished grind: the end time is already past.
            em.EnsureComponent<ActiveReagentGrinderComponent>(grinder);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedSolutionContainerSystem>().TryGetFitsInDispenser(beaker, out _, out var solution), Is.True);
            var used = 100 - em.GetComponent<StackComponent>(ingots).Count;
            Assert.That(used, Is.GreaterThan(0), "nothing was ground");
            Assert.That(solution!.Volume, Is.EqualTo(FixedPoint2.New(used * 10)), "the beaker didn't get every ingot used, at 10u each");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2430: a synthetic body of an organic species is heard when it beeps; an organic one still isn't.</summary>
    [TestCase(WGBiotype.Synthetic, true)]
    [TestCase(WGBiotype.Organic, false)]
    public async Task SyntheticBodiesBeep(WGBiotype biotype, bool heard)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobReptilian", map.GridCoords);
            server.System<WGBiotypeSystem>().Apply(mob, biotype, server.ProtoMan.Index<SpeciesPrototype>("Reptilian"));
            foreach (var emote in new[] { "Beep", "Buzz", "Buzz-Two", "Chime", "Ping" })
            {
                var ev = new EmoteEvent(server.ProtoMan.Index<EmotePrototype>(emote));
                em.EventBus.RaiseLocalEvent(mob, ref ev);
                Assert.That(ev.Handled, Is.EqualTo(heard), emote);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2433: a surgeon without gloves or a mask infects a living patient, not a machine.</summary>
    [Test]
    public async Task BareHandsDontInfectMachines()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(Operate(WGBiotype.Organic), Is.GreaterThan(FixedPoint2.Zero), "the organic patient wasn't infected");
            Assert.That(Operate(WGBiotype.Synthetic), Is.EqualTo(FixedPoint2.Zero), "the machine was infected");
        });

        await pair.CleanReturnAsync();
        return;

        FixedPoint2 Operate(WGBiotype biotype)
        {
            var surgeon = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var patient = em.SpawnAttachedTo("MobReptilian", map.GridCoords);
            server.System<WGBiotypeSystem>().Apply(patient, biotype, server.ProtoMan.Index<SpeciesPrototype>("Reptilian"));
            var torso = server.System<SharedBodySystem>().GetBodyChildren(patient)
                .Single(part => part.Component.PartType == BodyPartType.Torso).Id;
            var before = em.GetComponent<DamageableComponent>(patient).TotalDamage;
            var step = em.SpawnAttachedTo("WGTestBareSurgeryStep", map.GridCoords);
            var ev = new SurgeryStepEvent(surgeon, patient, torso, new List<EntityUid>(), step);
            em.EventBus.RaiseLocalEvent(step, ref ev);
            return em.GetComponent<DamageableComponent>(patient).TotalDamage - before;
        }
    }

    /// <summary>Report 2432: better parts speed up the thermobath and enlarge the silos, and worse ones spill nothing.</summary>
    [Test]
    public async Task BetterPartsUpgradeTheBathAndSilos()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid bath = default, chemicals = default, parts = default;

        await server.WaitPost(() =>
        {
            bath = em.SpawnAttachedTo("MachineThermobath", map.GridCoords);
            chemicals = em.SpawnAttachedTo("WGMachineChemicalSilo", map.GridCoords);
            parts = em.SpawnAttachedTo("WGMachinePartsSilo", map.GridCoords);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var silos = server.System<FabricationSiloSystem>();
            var silo = em.GetComponent<FabricationSiloComponent>(chemicals);
            Assert.That(silos.TryGetSolution((chemicals, silo), out var soln, out var tank), Is.True);
            Assert.That(tank!.MaxVolume, Is.EqualTo(FixedPoint2.New(1500)));

            Refresh(bath, "Capacitor", 3f);
            var heater = em.GetComponent<ThermoregulatorComponent>(bath);
            Assert.That(heater.HeatingPower, Is.EqualTo(2700f).Within(0.1f));
            Assert.That(heater.CoolingPower, Is.EqualTo(900f).Within(0.1f));

            Refresh(parts, "MatterBin", 3f);
            Assert.That(em.GetComponent<FabricationSiloComponent>(parts).PartsLimit, Is.EqualTo(1000));

            Refresh(chemicals, "MatterBin", 3f);
            Assert.That(tank.MaxVolume, Is.EqualTo(FixedPoint2.New(3000)));
            Assert.That(solutions.TryAddReagent(soln!.Value, "Silicon", FixedPoint2.New(2000)), Is.True);

            Refresh(chemicals, "MatterBin", 1f);
            Assert.That(tank.Volume, Is.EqualTo(FixedPoint2.New(2000)), "a smaller tank lost stock");
            Assert.That(tank.AvailableVolume, Is.EqualTo(FixedPoint2.Zero));
        });

        await pair.CleanReturnAsync();
        return;

        void Refresh(EntityUid machine, string part, float rating)
        {
            var ratings = server.System<ConstructionSystem>().GetPartsRatings(new List<MachinePartState>());
            ratings[part] = rating;
            em.EventBus.RaiseLocalEvent(machine, new RefreshPartsEvent { PartRatings = ratings });
        }
    }

    /// <summary>
    /// Report 2429: an NPC dressed for a cold world keeps a hardsuit, which is warm enough, and drops a vest a player may
    /// have put on him. One no player has driven has his vest replaced outright.
    /// </summary>
    [TestCase("ClothingOuterHardsuitSyndie", true, true, true)]
    [TestCase("ClothingOuterVest", true, false, true)]
    [TestCase("ClothingOuterVest", false, false, false)]
    public async Task NpcGearDeletesNoPlayersSuit(string worn, bool played, bool kept, bool exists)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid npc = default;
        EntityUid clothes = default;

        await server.WaitAssertion(() =>
        {
            npc = em.SpawnAttachedTo("WGStrangerBeggar", map.GridCoords);
            var inventory = server.System<InventorySystem>();
            inventory.TryUnequip(npc, "outerClothing", silent: true, force: true);
            clothes = em.SpawnAttachedTo(worn, map.GridCoords);
            Assert.That(inventory.TryEquip(npc, clothes, "outerClothing", silent: true, force: true), Is.True);
            if (played)
                server.PlayerMan.SetAttachedEntity(pair.Player!, npc);
        });
        await pair.RunSeconds(3);

        await server.WaitPost(() =>
        {
            if (played)
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);

            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = 150f };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OneAtmosphere * air.Volume / (Atmospherics.R * air.Temperature));
            server.System<WGPlanetNpcGearSystem>().Dress(npc, map.MapUid, air);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(clothes), Is.EqualTo(exists), "the clothes he had on");
            Assert.That(server.System<InventorySystem>().TryGetSlotEntity(npc, "outerClothing", out var now), Is.True);
            Assert.That(now == clothes, Is.EqualTo(kept), "what he wears now");
        });

        await pair.CleanReturnAsync();
    }
}
