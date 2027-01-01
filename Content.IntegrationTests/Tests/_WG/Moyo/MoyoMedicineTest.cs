#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._Onyx.Wounds;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server._WG.Wolfmed.Medical;
using Content.Server.Medical;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared._WG.Wolfmed.Medical;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Traits;
using NUnit.Framework;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// Moyo medicine, from the playtest of 2026-11-24: the analyzer told the medic to transfuse a patient no blood pack
/// could refill, and read "no oxygen" and "Not breathing" off a body that never breathed. The deep-blue pack refills
/// a Moyo and heals the Bloodloss the gap stood for and refuses anyone else; the analyzer and the explanation card
/// say it all in Moyo words. The membrane knits its own Brute and Burn for water, never deep-blue.
/// </summary>
[TestFixture]
public sealed class MoyoMedicineTest : WolfmedGameTest
{
    private static readonly ProtoId<WGOrganOptionPrototype> MendingMarrow = "WGMendingMarrow";

    /// <summary>A Moyo that makes no deep-blue of its own, so every unit that moves is the drip's.</summary>
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGMoyoTestNoRefill
  parent: WGMobMoyo
  components:
  - type: WGMoyoDeepBlue
    refillPerSecond: 0
";

    [Test]
    public async Task DeepBluePackRefillsAMoyoOnlyTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bloodstream = server.System<BloodstreamSystem>();
        var damageable = server.System<WolfmedDamageableSystem>();
        var deepBlue = server.System<WGMoyoDeepBlueSystem>();

        EntityUid moyo = default, human = default, pack = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            pack = SEntMan.SpawnAttachedTo("WGDeepBluePack", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var packComp = SEntMan.GetComponent<WGMoyoDeepBluePackComponent>(pack);
            var count = SEntMan.GetComponent<StackComponent>(pack).Count;

            // Bled by a third, with the Bloodloss ledger the bloodstream would have written for it.
            var blood = SEntMan.GetComponent<BloodstreamComponent>(moyo);
            FixedPoint2 maxBlood = blood.BloodMaxVolume;
            Assert.That(bloodstream.TryModifyBloodLevel(moyo, -(maxBlood.Float() / 3f)), "Could not bleed the Moyo.");
            damageable.ChangeDamage(moyo, new DamageSpecifier { DamageDict = { ["Bloodloss"] = FixedPoint2.New(50) } },
                ignoreResistances: true, interruptsDoAfters: false);
            var before = bloodstream.GetBloodLevelPercentage(moyo);
            var ledgerBefore = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict.GetValueOrDefault("Bloodloss").Float();
            Assert.That(ledgerBefore, Is.GreaterThan(0f), "The Bloodloss ledger did not take the entry.");

            Assert.That(deepBlue.CanTransfuse(human, null, false), Is.False, "A deep-blue pack found something to give a human.");
            Assert.That(deepBlue.Transfuse((pack, packComp), human), Is.EqualTo(0f), "A deep-blue pack went into a human.");

            var added = deepBlue.Transfuse((pack, packComp), moyo);
            var ledger = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict.GetValueOrDefault("Bloodloss").Float();
            Assert.Multiple(() =>
            {
                Assert.That(added, Is.EqualTo(packComp.Amount).Within(0.01f), "The pack did not give its full amount.");
                Assert.That(bloodstream.GetBloodLevelPercentage(moyo), Is.EqualTo(before + packComp.Amount / maxBlood.Float()).Within(0.01f),
                    "The deep-blue did not reach the bloodstream.");
                Assert.That(ledgerBefore - ledger, Is.EqualTo(packComp.Amount).Within(0.5f),
                    $"The Bloodloss ledger went from {ledgerBefore} to {ledger}; the pack should heal it a unit for a unit.");
                Assert.That(SEntMan.GetComponent<StackComponent>(pack).Count, Is.EqualTo(count - 1), "The pack was not spent.");
            });

            // Full: nothing to give.
            deepBlue.Refill(moyo, 1000f);
            Assert.That(deepBlue.CanTransfuse(moyo, null, false), Is.False, "A pack found room in a full Moyo.");
        });
    }

    /// <summary>
    /// Bug report of 2026-12-01: a deep-blue pack could not be got into a dead Moyo. A medic's click with the pack on
    /// a Moyo that bled out and died has to put the pack's deep-blue in and take its Bloodloss off, as a blood pack
    /// does for a human on the way to the paddles.
    /// </summary>
    [Test]
    public async Task DeepBluePackReachesADeadMoyoTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bloodstream = server.System<BloodstreamSystem>();
        var damageable = server.System<WolfmedDamageableSystem>();
        var deepBlue = server.System<WGMoyoDeepBlueSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var mobState = server.System<MobStateSystem>();
        var hands = server.System<SharedHandsSystem>();
        var interaction = server.System<SharedInteractionSystem>();

        EntityUid moyo = default, medic = default, pack = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            medic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            pack = SEntMan.SpawnAttachedTo("WGDeepBluePack", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        // Bled to two fifths, the Bloodloss ledger as full as a bleed-out leaves it, then dead.
        await server.WaitAssertion(() =>
        {
            var blood = SEntMan.GetComponent<BloodstreamComponent>(moyo);
            Assert.That(bloodstream.TryModifyBloodLevel(moyo, -(blood.BloodMaxVolume * 0.6f)), "Could not bleed the Moyo.");
            damageable.ChangeDamage(moyo, new DamageSpecifier { DamageDict = { ["Bloodloss"] = FixedPoint2.New(200) } },
                ignoreResistances: true, interruptsDoAfters: false);
            Assert.That(life.StartArrest(moyo, "blood", atOnce: true), "The fixture could not stop the heart.");
            Assert.That(life.Kill(moyo), "The fixture could not kill the Moyo.");
        });
        await Pair.RunSeconds(2);

        float before = 0f, ledgerBefore = 0f, amount = 0f, max = 0f;
        var count = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsDead(moyo), "The Moyo is not dead.");
            var packComp = SEntMan.GetComponent<WGMoyoDeepBluePackComponent>(pack);
            amount = packComp.Amount;
            FixedPoint2 maxBlood = SEntMan.GetComponent<BloodstreamComponent>(moyo).BloodMaxVolume;
            max = maxBlood.Float();
            count = SEntMan.GetComponent<StackComponent>(pack).Count;
            before = bloodstream.GetBloodLevelPercentage(moyo);
            ledgerBefore = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict.GetValueOrDefault("Bloodloss").Float();
            TestContext.Out.WriteLine($"dead Moyo: deep-blue {before:P0}, Bloodloss {ledgerBefore}");

            Assert.That(deepBlue.CanTransfuse(moyo, null, false), "The pack found nothing to give a dead Moyo.");
            Assert.That(hands.TryPickupAnyHand(medic, pack, checkActionBlocker: false), "The medic could not take the pack.");
            Assert.That(interaction.InteractUsing(medic, pack, moyo, SEntMan.GetComponent<TransformComponent>(moyo).Coordinates),
                "The click with the pack on the dead Moyo did nothing.");
        });
        await Pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var after = bloodstream.GetBloodLevelPercentage(moyo);
            var ledger = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict.GetValueOrDefault("Bloodloss").Float();
            TestContext.Out.WriteLine($"after the pack: deep-blue {after:P0}, Bloodloss {ledger}");
            Assert.Multiple(() =>
            {
                Assert.That(after, Is.EqualTo(before + amount / max).Within(0.01f), "The pack's deep-blue did not reach the dead Moyo.");
                Assert.That(ledgerBefore - ledger, Is.EqualTo(amount).Within(0.5f),
                    $"The Bloodloss ledger went from {ledgerBefore} to {ledger}; the pack should heal it a unit for a unit.");
                Assert.That(SEntMan.GetComponent<StackComponent>(pack).Count, Is.EqualTo(count - 1), "The pack was not spent.");
            });
        });
    }

    /// <summary>
    /// Bug report of 2026-12-01: deep-blue drawn from a donor and hung on an IV drip stayed in the beaker, because the
    /// drip handed a Moyo's own blood to the bloodstream, which refuses a Moyo every unit. It now goes in, into a dead
    /// Moyo as into a living one, with the Bloodloss it stood for. A hung blood pack still gives a Moyo nothing.
    /// </summary>
    [Test]
    public async Task DeepBlueOnADripReachesAMoyoTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bloodstream = server.System<BloodstreamSystem>();
        var damageable = server.System<WolfmedDamageableSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var mobState = server.System<MobStateSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var containers = server.System<SharedContainerSystem>();
        var stacks = server.System<SharedStackSystem>();
        var iv = server.System<WolfmedIvDripSystem>();
        const float hung = 50f;
        const int packs = 3;

        // (label, what hangs on the drip, the blood left in the body, dead)
        var cases = new[]
        {
            ("living Moyo, deep-blue", "Beaker", 0.7f, false),
            ("dead Moyo, deep-blue", "Beaker", 0.4f, true),
            ("living Moyo, blood packs", WolfmedIvDripSystem.PackPrototype.Id, 0.7f, false),
        };
        var bodies = new EntityUid[cases.Length];
        var items = new EntityUid[cases.Length];
        var before = new float[cases.Length];

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < cases.Length; i++)
            {
                var (label, item, left, dead) = cases[i];
                var at = map.GridCoords.Offset(new Vector2(0f, i * 3f));
                bodies[i] = SEntMan.SpawnAttachedTo("WGMoyoTestNoRefill", at.Offset(new Vector2(1f, 0f)));
                var blood = SEntMan.GetComponent<BloodstreamComponent>(bodies[i]);
                Assert.That(bloodstream.TryModifyBloodLevel(bodies[i], -(blood.BloodMaxVolume * (1f - left))), $"{label}: could not bleed the body.");
                damageable.ChangeDamage(bodies[i], new DamageSpecifier { DamageDict = { ["Bloodloss"] = FixedPoint2.New(100) } },
                    ignoreResistances: true, interruptsDoAfters: false);
                if (dead)
                {
                    Assert.That(life.StartArrest(bodies[i], "blood", atOnce: true), $"{label}: the fixture could not stop the heart.");
                    Assert.That(life.Kill(bodies[i]), $"{label}: the fixture could not kill the body.");
                }

                var uid = SEntMan.SpawnAttachedTo("WGWolfmedIvDrip", at);
                var drip = (uid, SEntMan.GetComponent<WolfmedIvDripComponent>(uid));
                items[i] = SEntMan.SpawnAttachedTo(item, at);
                if (item == "Beaker")
                {
                    Assert.That(solutions.TryGetFitsInDispenser(items[i], out var soln, out _), $"{label}: the beaker holds nothing.");
                    Assert.That(solutions.TryAddReagent(soln!.Value, "WGDeepBlue", FixedPoint2.New(hung)), $"{label}: could not fill the beaker.");
                }
                else
                {
                    stacks.SetCount(items[i], packs);
                }

                Assert.That(containers.TryGetContainer(uid, WolfmedIvDripComponent.ContainerId, out var slot), $"{label}: the drip has no hook.");
                Assert.That(iv.Fits(drip, items[i]), $"{label}: {item} does not fit the drip.");
                Assert.That(containers.Insert(items[i], slot!), $"{label}: could not hang {item}.");
                iv.Attach(drip, bodies[i]);
                before[i] = bloodstream.GetBloodLevelPercentage(bodies[i]);
            }
        });
        // Fifty units at the drip's five a second, and time over.
        await Pair.RunSeconds(15);

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < cases.Length; i++)
            {
                var (label, item, _, dead) = cases[i];
                FixedPoint2 max = SEntMan.GetComponent<BloodstreamComponent>(bodies[i]).BloodMaxVolume;
                var gained = (bloodstream.GetBloodLevelPercentage(bodies[i]) - before[i]) * max.Float();
                var ledger = SEntMan.GetComponent<DamageableComponent>(bodies[i]).Damage.DamageDict.GetValueOrDefault("Bloodloss").Float();
                Assert.That(mobState.IsDead(bodies[i]), Is.EqualTo(dead), $"{label}: the body changed state under the test.");

                if (item != "Beaker")
                {
                    // The drip opens one pack and holds it: the bloodstream takes none of it.
                    Assert.That(gained, Is.EqualTo(0f).Within(0.01f), $"{label}: a blood pack on a drip put {gained} u into a Moyo.");
                    continue;
                }

                Assert.That(solutions.TryGetFitsInDispenser(items[i], out _, out var beaker), $"{label}: the beaker is gone.");
                // A living body still under its bloodloss line writes a little Bloodloss of its own meanwhile.
                var slack = dead ? 1f : 5f;
                Assert.Multiple(() =>
                {
                    Assert.That(gained, Is.EqualTo(hung).Within(0.5f), $"{label}: {gained} u of the drip's {hung} u reached the body.");
                    Assert.That(beaker!.Volume.Float(), Is.EqualTo(0f).Within(0.5f), $"{label}: {beaker.Volume} u stayed in the beaker.");
                    Assert.That(ledger, Is.EqualTo(100f - hung).Within(slack), $"{label}: Bloodloss stands at {ledger}; the drip should heal it a unit for a unit.");
                });
            }
        });
    }

    /// <summary>
    /// The blood substitute asked for on 2026-12-01: copper, which deep-blue is built on. While a dose lasts, a living
    /// Moyo's macrochondria makes 0.4 u of deep-blue a second from it, the rate copper rebuilds an arachnid's blood and
    /// iron a human's, and takes no poison from it. A dead Moyo metabolises nothing, so copper does nothing for it.
    /// </summary>
    [Test]
    public async Task CopperRebuildsALivingMoyosDeepBlueTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bloodstream = server.System<BloodstreamSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        const float dose = 30f;
        const int seconds = 60;

        EntityUid living = default, dead = default;
        float livingBefore = 0f, deadBefore = 0f;
        await server.WaitAssertion(() =>
        {
            living = SEntMan.SpawnAttachedTo("WGMoyoTestNoRefill", map.GridCoords);
            dead = SEntMan.SpawnAttachedTo("WGMoyoTestNoRefill", map.GridCoords.Offset(new Vector2(3f, 0f)));
            foreach (var (body, left) in new[] { (living, 0.8f), (dead, 0.4f) })
            {
                var blood = SEntMan.GetComponent<BloodstreamComponent>(body);
                Assert.That(bloodstream.TryModifyBloodLevel(body, -(blood.BloodMaxVolume * (1f - left))), "Could not bleed the Moyo.");
            }

            Assert.That(life.StartArrest(dead, "blood", atOnce: true), "The fixture could not stop the heart.");
            Assert.That(life.Kill(dead), "The fixture could not kill the Moyo.");
        });
        await Pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            foreach (var body in new[] { living, dead })
            {
                Assert.That(solutions.TryGetInjectableSolution(body, out var chem, out _), "The Moyo has no chem stream.");
                Assert.That(solutions.TryAddReagent(chem!.Value, "Copper", FixedPoint2.New(dose)), "The copper did not go in.");
            }

            livingBefore = bloodstream.GetBloodLevelPercentage(living);
            deadBefore = bloodstream.GetBloodLevelPercentage(dead);
        });
        // The dose outlasts the minute: the metabolizer takes a reagent at its last group's rate, copper's 0.1 u a second.
        await Pair.RunSeconds(seconds);

        await server.WaitAssertion(() =>
        {
            FixedPoint2 max = SEntMan.GetComponent<BloodstreamComponent>(living).BloodMaxVolume;
            var gained = (bloodstream.GetBloodLevelPercentage(living) - livingBefore) * max.Float();
            var deadGained = (bloodstream.GetBloodLevelPercentage(dead) - deadBefore) * max.Float();
            var poison = SEntMan.GetComponent<DamageableComponent>(living).Damage.DamageDict.GetValueOrDefault("Poison").Float();
            var left = solutions.TryGetInjectableSolution(living, out _, out var chem) ? chem.Volume.Float() : -1f;
            TestContext.Out.WriteLine($"{seconds} s on {dose} u of copper: {gained:F1} u of deep-blue in a living Moyo, {deadGained:F1} u in a dead one, {poison} Poison, {left} u of copper left");
            Assert.Multiple(() =>
            {
                Assert.That(gained, Is.EqualTo(0.4f * seconds).Within(1.5f), $"Copper rebuilt {gained} u of deep-blue in {seconds} s; 0.4 u a second is {0.4f * seconds} u.");
                Assert.That(poison, Is.EqualTo(0f), "Copper poisoned a Moyo.");
                Assert.That(deadGained, Is.EqualTo(0f).Within(0.01f), "Copper rebuilt deep-blue in a dead Moyo.");
            });
        });
    }

    /// <summary>
    /// The membrane knits itself: a hurt Moyo heals a little Brute and Burn a second for water, nothing while it bleeds,
    /// nothing once Parched, and never the Bloodloss its deep-blue gap stands for. The Platelet Factories trait is
    /// refused to the species, and taken off a Moyo that somehow has it.
    /// </summary>
    [Test]
    public async Task MembraneKnitsItselfForWaterTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bleeding = server.System<WoundBleedingSystem>();
        var damageable = server.System<WolfmedDamageableSystem>();
        var upstreamDamage = server.System<DamageableSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var regeneration = server.System<WGMoyoRegenerationSystem>();
        var thirstSystem = server.System<ThirstSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(prototypes.Index(MendingMarrow).SpeciesBlacklist.Contains("WGMoyo"),
                "Mending marrow is still offered to a Moyo.");

            var comp = SEntMan.GetComponent<WGMoyoRegenerationComponent>(moyo);
            var damage = SEntMan.GetComponent<DamageableComponent>(moyo);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);

            // A bruise, a burn and the Bloodloss of a deep-blue gap. Half a minute of knitting.
            damageable.ChangeDamage(moyo, new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(20), ["Heat"] = FixedPoint2.New(20), ["Bloodloss"] = FixedPoint2.New(10) } },
                ignoreResistances: true);
            Assert.That(life.GetBleedRate(moyo), Is.EqualTo(0f), "A bruise and a burn should not bleed.");
            var totalBefore = damage.TotalDamage;
            var thirstBefore = thirst.CurrentThirst;
            for (var second = 0; second < 30; second++)
                regeneration.Heal((moyo, comp), damage, 1f);

            var blunt = damage.Damage.DamageDict.GetValueOrDefault("Blunt");
            var heat = damage.Damage.DamageDict.GetValueOrDefault("Heat");
            var points = (totalBefore - damage.TotalDamage).Float();
            Assert.Multiple(() =>
            {
                Assert.That(blunt.Float(), Is.InRange(8f, 19f), $"Blunt is at {blunt} after half a minute; the membrane should knit about 3 of it.");
                Assert.That(heat.Float(), Is.InRange(8f, 19f), $"Heat is at {heat} after half a minute; the membrane should knit about 3 of it.");
                Assert.That(damage.Damage.DamageDict.GetValueOrDefault("Bloodloss"), Is.EqualTo(FixedPoint2.New(10)), "Knitting restored deep-blue; only a pack and the body's own making do that.");
                Assert.That(thirstBefore - thirst.CurrentThirst, Is.EqualTo(points * 0.5f).Within(0.3f), $"Knitting {points} points cost {thirstBefore - thirst.CurrentThirst} thirst; it should cost half a point of water each.");
            });

            // Bleeding, nothing knits: the deep-blue has to stay in first.
            upstreamDamage.TryChangeDamage(moyo, new DamageSpecifier { DamageDict = { ["Slash"] = FixedPoint2.New(30) } },
                ignoreResistances: true, origin: null, targetPart: TargetBodyPart.Torso);
            Assert.That(life.GetBleedRate(moyo), Is.GreaterThan(0f), "A deep cut to the trunk should bleed.");
            for (var second = 0; second < 10; second++)
                regeneration.Heal((moyo, comp), damage, 1f);
            Assert.That(damage.Damage.DamageDict.GetValueOrDefault("Blunt"), Is.EqualTo(blunt), "The membrane knitted while the body bled.");
            Assert.That(bleeding.StopBodyBleeding(moyo), "The bleeding would not stop.");
        });

        await Pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoRegenerationComponent>(moyo);
            var damage = SEntMan.GetComponent<DamageableComponent>(moyo);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Assert.That(life.GetBleedRate(moyo), Is.EqualTo(0f), "The bleeding did not stop.");
            var blunt = damage.Damage.DamageDict.GetValueOrDefault("Blunt");
            regeneration.Heal((moyo, comp), damage, 1f);
            Assert.That(damage.Damage.DamageDict.GetValueOrDefault("Blunt"), Is.LessThan(blunt), "The membrane did not take up knitting once the bleeding stopped.");

            // Parched, there is no water to knit with.
            thirstSystem.SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Parched] - 1f);
            var heat = damage.Damage.DamageDict.GetValueOrDefault("Heat");
            regeneration.Heal((moyo, comp), damage, 1f);
            Assert.That(damage.Damage.DamageDict.GetValueOrDefault("Heat"), Is.EqualTo(heat), "A Parched membrane knitted.");

            SEntMan.AddComponent<PlateletFactoriesComponent>(moyo);
        });

        await Pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<PlateletFactoriesComponent>(moyo), Is.False, "A Moyo kept Platelet Factories on top of its own knitting."));
    }

    [Test]
    public async Task AnalyzerAndCardSpeakMoyoTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var analyzer = server.System<HealthAnalyzerSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            foreach (var body in new[] { moyo, human })
                Assert.That(life.StartArrest(body, "oxygen", atOnce: true), "The fixture could not stop the heart.");
        });
        await Pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var report = analyzer.BuildVitals(moyo);
            var control = analyzer.BuildVitals(human);
            Assert.That(report, Is.Not.Null, "The analyzer has no vitals for a Moyo.");
            Assert.That(control, Is.Not.Null, "The analyzer has no vitals for a human.");

            var state = WolfmedVitalsText.StateLine(report!);
            var vitals = WolfmedVitalsText.VitalsLine(report!);
            var controlState = WolfmedVitalsText.StateLine(control!);
            var controlVitals = WolfmedVitalsText.VitalsLine(control!);
            var rows = WolfmedExplanationCard.Rows(prototypes, SEntMan.GetComponent<WolfmedConsciousnessComponent>(moyo), null);
            var card = string.Join("\n", rows.Select(row => row.Text));
            var controlRows = WolfmedExplanationCard.Rows(prototypes, SEntMan.GetComponent<WolfmedConsciousnessComponent>(human), null);
            var controlCard = string.Join("\n", controlRows.Select(row => row.Text));
            Assert.Multiple(() =>
            {
                Assert.That(report!.Words, Is.EqualTo("moyo"), "The Moyo's vitals carry no species words.");
                Assert.That(controlState, Does.Contain("oxygen"), $"The human's state line reads {controlState}.");
                Assert.That(controlVitals, Does.Contain("Not breathing"), $"The human's vitals line reads {controlVitals}.");
                Assert.That(controlCard, Does.Contain("oxygen").And.Contain("Not breathing"), $"The human's card reads:\n{controlCard}");

                Assert.That(state, Does.Contain("Deep-Blue starved").And.Not.Contain("oxygen"), $"The Moyo's state line reads {state}.");
                Assert.That(vitals, Does.Not.Contain("breathing").IgnoreCase, $"The Moyo's vitals line reads {vitals}.");
                Assert.That(card, Does.Contain("Deep-Blue starved").And.Not.Contain("oxygen").And.Not.Contain("breathing"),
                    $"The Moyo's card reads:\n{card}");

                Assert.That(WolfmedVitalsText.Worded("wolfmed-vitals-aid-circulation", report.Words), Is.EqualTo("transfuse Deep-Blue"));
                Assert.That(WolfmedVitalsText.Worded("wolfmed-vitals-aid-circulation", null), Is.EqualTo("transfuse"));
                Assert.That(WolfmedVitalsText.Worded("wolfmed-vitals-aid-arrest", report.Words), Is.EqualTo(WolfmedVitalsText.Worded("wolfmed-vitals-aid-arrest", null)),
                    "A key with no Moyo string should fall back to the plain one.");
            });
        });
    }

    /// <summary>
    /// Wounds outlast the damage behind them: the knitting takes damage off faster than it closes wounds, and it used
    /// to stop at zero damage with Minor wounds left on every limb (playtest of 2026-11-30). It goes on, for the same
    /// water, until the last wound it can close has closed, and then costs nothing.
    /// </summary>
    [Test]
    public async Task MembraneKnitsUntilTheWoundsCloseTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bleeding = server.System<WoundBleedingSystem>();
        var upstreamDamage = server.System<DamageableSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var regeneration = server.System<WGMoyoRegenerationSystem>();
        var thirstSystem = server.System<ThirstSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // Bruises and a burn over three parts, as a few hits leave them, and the bleeding staunched.
            foreach (var (part, type) in new[] { (TargetBodyPart.LeftArm, "Blunt"), (TargetBodyPart.RightLeg, "Blunt"), (TargetBodyPart.Torso, "Heat") })
            {
                upstreamDamage.TryChangeDamage(moyo, new DamageSpecifier { DamageDict = { [type] = FixedPoint2.New(15) } },
                    ignoreResistances: true, origin: null, targetPart: part);
            }

            if (life.GetBleedRate(moyo) > 0f)
                Assert.That(bleeding.StopBodyBleeding(moyo), "The bleeding would not stop.");
        });

        await Pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGMoyoRegenerationComponent>(moyo);
            var damage = SEntMan.GetComponent<DamageableComponent>(moyo);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            thirstSystem.SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Okay]);

            Assert.That(life.GetBleedRate(moyo), Is.EqualTo(0f), "The bleeding did not stop.");
            Assert.That(OpenWoundSeverity(moyo), Is.GreaterThan(FixedPoint2.Zero), "The hits left no wounds to close.");

            var seconds = 0;
            for (; seconds < 900 && damage.TotalDamage > FixedPoint2.Zero; seconds++)
                regeneration.Heal((moyo, comp), damage, 1f);
            Assert.That(damage.TotalDamage, Is.EqualTo(FixedPoint2.Zero), $"The damage did not knit away in {seconds} seconds.");

            // What the damage left behind, and a bruise with no damage behind it at all, as a damage-only heal leaves.
            var arm = SEntMan.System<SharedBodySystem>().GetBodyChildren(moyo)
                .First(part => part.Component.PartType == BodyPartType.Arm).Id;
            Assert.That(SEntMan.System<WoundSystem>().CreateOrMergeWound(arm, "WGMoyoBluntWound", 4), Is.Not.Null,
                "The arm took no bruise.");
            // A fresh Minor bruise rolls a 25 % bleed, and the membrane does not knit a bleeding body.
            if (life.GetBleedRate(moyo) > 0f)
                Assert.That(bleeding.StopBodyBleeding(moyo), "The bruise's bleeding would not stop.");
            var left = OpenWoundSeverity(moyo);
            var thirstAtZero = thirst.CurrentThirst;
            for (var second = 0; second < 600 && OpenWoundSeverity(moyo) > FixedPoint2.Zero; second++)
                regeneration.Heal((moyo, comp), damage, 1f);

            Assert.That(OpenWoundSeverity(moyo), Is.EqualTo(FixedPoint2.Zero),
                $"{left} of wound severity was left when the damage reached zero after {seconds} seconds, and {OpenWoundSeverity(moyo)} never closed.");
            Assert.That(thirstAtZero - thirst.CurrentThirst, Is.EqualTo(left.Float() * comp.ThirstPerPoint).Within(0.3f),
                $"Closing {left} of wound severity with no damage left cost {thirstAtZero - thirst.CurrentThirst} thirst; it should cost half a point of water each.");

            // Whole again: nothing to knit, nothing to pay.
            var thirstWhole = thirst.CurrentThirst;
            regeneration.Heal((moyo, comp), damage, 1f);
            Assert.That(thirst.CurrentThirst, Is.EqualTo(thirstWhole), "A whole Moyo paid water for knitting nothing.");
        });
    }

    /// <summary>The severity of every wound on the body the knitting can close: open flesh wounds that heal at all.</summary>
    private FixedPoint2 OpenWoundSeverity(EntityUid body)
    {
        var prototypes = Pair.Server.ResolveDependency<IPrototypeManager>();
        var wounds = SEntMan.System<WoundSystem>();
        var total = FixedPoint2.Zero;
        foreach (var (part, _) in SEntMan.System<SharedBodySystem>().GetBodyChildren(body))
        {
            foreach (var wound in wounds.GetWounds(part))
            {
                if (wound.Comp.State is WoundState.Open or WoundState.Stabilized &&
                    prototypes.Index(wound.Comp.Prototype).HealingMultiplier > 0f)
                    total += wound.Comp.Severity;
            }
        }

        return total;
    }
}
