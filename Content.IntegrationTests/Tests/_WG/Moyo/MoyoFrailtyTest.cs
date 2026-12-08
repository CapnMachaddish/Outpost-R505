#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Electrocution;
using Content.Server.Temperature.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Flash;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Overlays;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// What the abyss costs a Moyo on a station and what it gives back: electric stuns and flashes land harder, running
/// is paid for in water, and a lost limb grows back for as long as the body has the deep-blue to build it.
/// </summary>
[TestFixture]
public sealed class MoyoFrailtyTest : WolfmedGameTest
{
    [Test]
    public async Task CurrentRunsThroughTheWholeBodyTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var stamina = server.System<StaminaSystem>();
        var electrocution = server.System<ElectrocutionSystem>();

        EntityUid moyo = default, human = default, baton = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            baton = SEntMan.SpawnEntity("Stunbaton", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            float Stamina(EntityUid uid) => SEntMan.GetComponent<StaminaComponent>(uid).StaminaDamage;

            // A baton's worth of stamina damage, and the same number with nothing electric behind it.
            stamina.TakeStaminaDamage(moyo, 20f, with: baton);
            stamina.TakeStaminaDamage(human, 20f, with: baton);
            Assert.Multiple(() =>
            {
                Assert.That(Stamina(moyo), Is.EqualTo(30f).Within(0.01f), "A stun baton should cost a Moyo half again the stamina.");
                Assert.That(Stamina(human), Is.EqualTo(20f).Within(0.01f), "A stun baton changed for a human.");
            });

            stamina.TakeStaminaDamage(moyo, 20f);
            Assert.That(Stamina(moyo), Is.EqualTo(50f).Within(0.01f), "Stamina damage with no current behind it was scaled.");

            var moyoStun = new WGContactStunModifyEvent();
            var humanStun = new WGContactStunModifyEvent();
            SEntMan.EventBus.RaiseLocalEvent(moyo, ref moyoStun);
            SEntMan.EventBus.RaiseLocalEvent(human, ref humanStun);
            Assert.Multiple(() =>
            {
                Assert.That(moyoStun.Multiplier, Is.EqualTo(1.5f), "A taser bolt should hold a Moyo half again as long.");
                Assert.That(humanStun.Multiplier, Is.EqualTo(1f), "A taser bolt changed for a human.");
            });

            var before = Stamina(moyo);
            var humanBefore = Stamina(human);
            Assert.That(electrocution.TryDoElectrocution(moyo, null, 5, TimeSpan.FromSeconds(2), true, ignoreInsulation: true),
                "The Moyo was not electrocuted.");
            Assert.That(electrocution.TryDoElectrocution(human, null, 5, TimeSpan.FromSeconds(2), true, ignoreInsulation: true),
                "The human was not electrocuted.");
            Assert.Multiple(() =>
            {
                Assert.That(Stamina(moyo) - before, Is.EqualTo(40f).Within(0.01f), "An electrocution should cost a Moyo 40 stamina.");
                Assert.That(Stamina(human) - humanBefore, Is.EqualTo(0f).Within(0.01f), "An electrocution cost a human stamina.");
            });
        });
    }

    [Test]
    public async Task FlashLastsLongerOnAbyssalEyesTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var flash = server.System<SharedFlashSystem>();
        var status = server.System<StatusEffectsSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(moyo), "A Moyo should have its dark sight.");

            double Flashed(EntityUid uid)
            {
                flash.Flash(uid, null, null, TimeSpan.FromSeconds(4), 0.8f, displayPopup: false);
                Assert.That(status.TryGetTime(uid, "Flashed", out var time), $"{uid} was not flashed.");
                return (time!.Value.Item2 - time.Value.Item1).TotalSeconds;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Flashed(moyo), Is.EqualTo(6d).Within(0.1d), "A four-second flash should blind a Moyo for six.");
                Assert.That(Flashed(human), Is.EqualTo(4d).Within(0.1d), "A flash changed for a human.");
                // A second flash inside the first sets no new end, so there is nothing new to stretch.
                Assert.That(Flashed(moyo), Is.EqualTo(6d).Within(0.1d), "A second flash inside the first stretched the blindness again.");
            });
        });

        // The effect runs out; a Moyo then flashes itself, which raises the event on it twice, as target and as user.
        await Pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            Assert.That(status.HasStatusEffect(moyo, "Flashed"), Is.False, "The first flash should have worn off.");
            flash.Flash(moyo, moyo, null, TimeSpan.FromSeconds(4), 0.8f, displayPopup: false);
            Assert.That(status.TryGetTime(moyo, "Flashed", out var time), "The Moyo did not flash itself.");
            Assert.That((time!.Value.Item2 - time.Value.Item1).TotalSeconds, Is.EqualTo(6d).Within(0.1d),
                "A self-flash should stretch the blindness once, not once as target and again as user.");
        });
    }

    /// <summary>
    /// Three Moyo in the same air: one at rest, one running, one running Parched with its exhaust switched off.
    /// Running costs the watered one thirst and no heat; the one with no water to shed it with keeps the heat.
    /// </summary>
    [Test]
    public async Task RunningIsPaidForInWaterTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var exertion = server.System<WGMoyoExertionSystem>();

        EntityUid resting = default, running = default, blocked = default;
        await server.WaitPost(() =>
        {
            resting = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
            running = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
            blocked = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        float Thirst(EntityUid uid) => SEntMan.GetComponent<ThirstComponent>(uid).CurrentThirst;
        float Temperature(EntityUid uid) => SEntMan.GetComponent<TemperatureComponent>(uid).CurrentTemperature;

        float restingBefore = 0f, runningBefore = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGSealedMembraneComponent>(running).Sealed, Is.False, "The test map's air sealed the membrane.");
            var vents = SEntMan.EntityQueryEnumerator<WGMoyoVentComponent, OrganComponent>();
            while (vents.MoveNext(out _, out var vent, out var organ))
            {
                if (organ.Body == blocked)
                    vent.ExhaustAbove = 1000f;
            }

            var dry = SEntMan.GetComponent<ThirstComponent>(blocked);
            server.System<ThirstSystem>().SetThirst(blocked, dry, dry.ThirstThresholds[ThirstThreshold.Parched] - 10f);
            restingBefore = Thirst(resting);
            runningBefore = Thirst(running);
        });

        for (var second = 0; second < 60; second++)
        {
            await server.WaitPost(() =>
            {
                exertion.Exert((running, SEntMan.GetComponent<WGMoyoExertionComponent>(running)), 1f);
                exertion.Exert((blocked, SEntMan.GetComponent<WGMoyoExertionComponent>(blocked)), 1f);
            });
            if (second < 59)
                await Pair.RunSeconds(1);
        }

        // Each body warms and cools on ticks of its own every second, so a temperature is the mean of the last one.
        float restingHeat = 0f, runningHeat = 0f, blockedHeat = 0f;
        var ticks = Pair.SecondsToTicks(1);
        for (var i = 0; i < ticks; i++)
        {
            await Pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                restingHeat += Temperature(resting) / ticks;
                runningHeat += Temperature(running) / ticks;
                blockedHeat += Temperature(blocked) / ticks;
            });
        }

        await server.WaitAssertion(() =>
        {
            var restCost = restingBefore - Thirst(resting);
            var runCost = runningBefore - Thirst(running);
            Assert.Multiple(() =>
            {
                Assert.That(runCost - restCost, Is.EqualTo(18f).Within(1f),
                    $"A minute of running cost {runCost} thirst against {restCost} at rest; it should cost 0.3 a second more.");
                Assert.That(runningHeat, Is.EqualTo(restingHeat).Within(0.5f),
                    $"The running Moyo is at {runningHeat} K against {restingHeat} K at rest; the steam should carry the heat off.");
                Assert.That(blockedHeat, Is.GreaterThan(runningHeat + 1f),
                    $"The Parched Moyo is at {blockedHeat} K against {runningHeat} K; with no water to shed it, the heat should stay.");
            });
        });
    }

    /// <summary>
    /// A hardsuit tells a human it shields from heat, but a Moyo cooks running in it, or in a coat: examining either,
    /// a Moyo is told so in place of the heat lines (Kiki, 2026-12-06). The Abyss scout armour holds nothing in.
    /// </summary>
    [Test]
    public async Task GearThatCooksAMoyoSaysSoTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var examine = server.System<ExamineSystemShared>();

        EntityUid moyo = default, human = default, hardsuit = default, coat = default, scout = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            hardsuit = SEntMan.SpawnEntity("ClothingOuterHardsuitEngineering", map.GridCoords);
            coat = SEntMan.SpawnEntity("ClothingOuterWinterCoat", map.GridCoords);
            scout = SEntMan.SpawnEntity("WGClothingOuterArmorAbyssScout", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        const string cooks = "Holds your own heat in";
        const string shields = "Shields you from heat";
        await server.WaitAssertion(() =>
        {
            string Text(EntityUid item, EntityUid viewer) => examine.GetExamineText(item, viewer).ToString();
            Assert.Multiple(() =>
            {
                Assert.That(Text(hardsuit, human), Does.Contain(shields).And.Not.Contain(cooks),
                    "A human should read the hardsuit's heat shielding.");
                Assert.That(Text(hardsuit, moyo), Does.Contain(cooks).And.Not.Contain(shields),
                    "A Moyo should be told a hardsuit cooks it, not that it shields from heat.");
                Assert.That(Text(coat, moyo), Does.Contain(cooks), "A Moyo should be told a winter coat cooks it.");
                Assert.That(Text(scout, moyo), Does.Not.Contain(cooks), "The Abyss scout armour lets a Moyo's heat out.");
            });
        });
    }

    [Test]
    public async Task LostLimbGrowsBackOnDeepBlueTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var bodies = server.System<SharedBodySystem>();
        var bleeding = server.System<WoundBleedingSystem>();
        var blood = server.System<BloodstreamSystem>();
        var infection = server.System<WolfmedInfectionSystem>();
        var regrowth = server.System<WGMoyoRegrowthSystem>();
        var wounds = server.System<WoundSystem>();
        const string marking = "WGMoyoMembraneRimLArm";

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var body = SEntMan.GetComponent<BodyComponent>(moyo);
            var stream = SEntMan.GetComponent<BloodstreamComponent>(moyo);
            var growth = SEntMan.GetComponent<WGMoyoRegrowthComponent>(moyo);
            var host = SEntMan.GetComponent<WoundHostComponent>(moyo);

            int Count(BodyPartType type) => bodies.GetBodyChildren(moyo, body).Count(part => part.Component.PartType == type);
            var torso = bodies.GetBodyChildren(moyo, body).Single(part => part.Component.PartType == BodyPartType.Torso).Id;
            var arm = bodies.GetBodyChildren(moyo, body)
                .Single(part => part.Component is { PartType: BodyPartType.Arm, Symmetry: BodyPartSymmetry.Left }).Id;

            // A marking on the arm, carried by the arm as a profile's would be, and on the body's record of its layers.
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(moyo);
            SEntMan.EnsureComponent<BodyPartAppearanceComponent>(arm);
            bodies.ModifyMarkings(moyo, arm, humanoid, HumanoidVisualLayers.LArm, marking);
            Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.Arms, marking, out _), "The arm marking did not go on.");
            regrowth.Snapshot((moyo, growth), body);
            Assert.That(growth.Markings.GetValueOrDefault(HumanoidVisualLayers.LArm)?.Select(m => m.MarkingId), Does.Contain(marking),
                "The body's record of the arm's layer does not carry the marking.");

            Assert.That(SEntMan.System<AmputationSystem>().TryAmputate(moyo, arm), "The arm did not come off.");
            Assert.That((Count(BodyPartType.Arm), Count(BodyPartType.Hand)), Is.EqualTo((1, 1)), "The arm did not take its hand with it.");
            Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.Arms, marking, out _), Is.False, "The lost arm left its marking on the body.");

            // The stump: a dismemberment wound that bleeds and can go bad, until the bleeding stops and the membrane seals it.
            var stump = wounds.GetWounds(torso).Single(wound => wound.Comp.Prototype == host.DismembermentWound).Owner;
            Assert.That(SEntMan.HasComponent<WolfmedInfectionComponent>(stump), "A fresh stump should be open to infection.");
            regrowth.SealStumps((moyo, growth), body);
            Assert.That(SEntMan.HasComponent<WolfmedSealedWoundComponent>(stump), Is.False, "The membrane sealed a stump that was still bleeding.");
            Assert.That(bleeding.StopBodyBleeding(moyo), "The stump was not bleeding to begin with.");
            regrowth.SealStumps((moyo, growth), body);
            infection.Contaminate(stump);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<WolfmedSealedWoundComponent>(stump), "The membrane did not seal the stump once it stopped bleeding.");
                Assert.That(SEntMan.HasComponent<WolfmedInfectionComponent>(stump), Is.False, "A sealed stump still carries an infection.");
            });

            void Fill()
            {
                if (blood.GetBloodLevelPercentage(moyo, stream) < 1f)
                    server.System<WGMoyoDeepBlueSystem>().Refill(moyo, 50f, stream);
            }

            // Short of deep-blue nothing grows, however long it waits.
            blood.TryModifyBloodLevel(moyo, -stream.BloodMaxVolume * 0.2f, stream);
            for (var second = 0; second < 400; second++)
                regrowth.Grow((moyo, growth), body, stream, 1f);
            Assert.That(Count(BodyPartType.Arm), Is.EqualTo(1), "A limb grew back on a body short of deep-blue.");

            // Full of it, the arm comes back first and the hand after.
            for (var second = 0; second < 360; second++)
            {
                Fill();
                regrowth.Grow((moyo, growth), body, stream, 1f);
            }

            Assert.Multiple(() =>
            {
                Assert.That(Count(BodyPartType.Arm), Is.EqualTo(2), "Six minutes on full deep-blue did not grow the arm back.");
                Assert.That(Count(BodyPartType.Hand), Is.EqualTo(1), "The hand came back with the arm; it should follow it.");
                Assert.That(wounds.GetWounds(torso).Select(wound => wound.Comp.Prototype),
                    Does.Not.Contain(host.AmputationConsequenceWound).And.Not.Contain(host.DismembermentWound),
                    "The regrown arm left its stump on the torso.");
            });

            // The new arm wears the marking the lost one did, from clear, and it fades back in over a minute.
            var grown = bodies.GetBodyChildren(moyo, body)
                .Single(part => part.Component is { PartType: BodyPartType.Arm, Symmetry: BodyPartSymmetry.Left }).Id;
            Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.Arms, marking, out var worn), "The regrown arm came back bare.");
            Assert.That(worn!.MarkingColors[0].A, Is.EqualTo(0f).Within(0.001f), "The regrown arm's marking should start clear and fade in.");
            Assert.That(SEntMan.GetComponent<BodyPartAppearanceComponent>(grown).Markings.GetValueOrDefault(HumanoidVisualLayers.LArm)?.Select(m => m.MarkingId),
                Does.Contain(marking), "The regrown arm does not carry its marking as its own.");
            regrowth.Fade((moyo, growth), 60f);
            Assert.That(worn.MarkingColors[0].A, Is.EqualTo(1f).Within(0.001f), "A minute on, the marking should be back to its full colour.");
            Assert.That(growth.Fading, Is.Empty, "The fade did not end with the minute.");

            for (var second = 0; second < 180; second++)
            {
                Fill();
                regrowth.Grow((moyo, growth), body, stream, 1f);
            }

            Assert.That(Count(BodyPartType.Hand), Is.EqualTo(2), "Three more minutes did not grow the hand back.");
            Fill();
            regrowth.Grow((moyo, growth), body, stream, 1f);
            Assert.That(growth.Growing, Is.Null, "A whole Moyo is still growing something.");
        });
    }
}
