#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.Client._WG.Wolfmed.Overlays;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Medical.SuitSensors;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Reagents;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Mobs.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;

/// <summary>Functional condition, persistent injuries and timed recovery across body types.</summary>
[TestFixture, TestOf(typeof(WolfmedConsciousnessSystem))]
public sealed class WolfmedCombatRecoveryTest : WolfmedGameTest
{
    private async Task WithPatient(string species, Action<WolfmedScenario, EntityUid, EntityCoordinates> check)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var scenario = new WolfmedScenario(SEntMan);
            check(scenario, SEntMan.SpawnAtPosition(species, map.GridCoords), map.GridCoords);
        });
    }

    [TestCase("MobHuman", "WGWolfmedGunshotWound", WolfmedCondition.Incapacitated)]
    [TestCase("MobIPC", "WGWolfmedDentWound", WolfmedCondition.Offline)]
    [TestCase("MobSynth", "WGWolfmedDentWound", WolfmedCondition.Offline)]
    public Task SevereInjuryRequiresTreatment(string species, string injury, WolfmedCondition expected) =>
        WithPatient(species, (s, body, _) =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var vitals = s.Vitals(body);
            var torso = wounds.CreateOrMergeWound(s.Part(body, BodyPartType.Torso), injury, 110);
            var head = wounds.CreateOrMergeWound(s.Part(body, BodyPartType.Head), injury, 110);
            Assert.That(torso, Is.Not.Null);
            Assert.That(head, Is.Not.Null);
            SEntMan.System<WolfmedPainReliefSystem>().AddDose(body, "stim", WolfmedPainReliefTier.Emergency,
                0, TimeSpan.FromSeconds(15), 0);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.Reading.Condition, Is.EqualTo(expected));
            Assert.That(vitals.TraumaLocked, Is.True);
            Assert.That(s.Consciousness.GetWakeWindow(body), Is.Null);
            Assert.That(s.Life.InArrest(body), Is.False);
            if (expected == WolfmedCondition.Offline)
                Assert.That(SEntMan.System<WGChassisPanelSystem>().TryReboot(body, body), Is.False);

            wounds.ChangeSeverity(head!.Value, -50);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.TraumaLocked, Is.True, "a partial repair inside the recovery band woke the patient");
            wounds.CloseWound(head.Value);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.TraumaLocked, Is.False);
            Assert.That(s.State(body), Is.Not.EqualTo(WolfmedConsciousness.Unconscious));
            Assert.That(SEntMan.HasComponent<WolfmedRecoveringComponent>(body), Is.True);
        });

    [TestCase(85f, 1f)]
    [TestCase(0f, 0f)]
    public async Task ChassisTraumaThreshold(float threshold, float expectedLoad)
    {
        await OverrideCVar(Side.Server, WolfmedCVars.TraumaThreshold, threshold);
        await WithPatient("MobIPC", (s, body, _) =>
        {
            var torso = s.Part(body, BodyPartType.Torso);
            Assert.That(SEntMan.System<WoundSystem>().CreateOrMergeWound(torso, "WGWolfmedDentWound", 105), Is.Not.Null);
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).Trauma, Is.EqualTo(expectedLoad));
        });
    }

    [TestCase("MobIPC")]
    [TestCase("MobSynth")]
    public Task RebootAvailableUntilStructuralFailure(string species) =>
        WithPatient(species, (s, body, _) =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var head = wounds.CreateOrMergeWound(s.Part(body, BodyPartType.Head), "WGWolfmedDentWound", 104);
            Assert.That(head, Is.Not.Null);
            Assert.That(wounds.CreateOrMergeWound(s.Part(body, BodyPartType.Torso), "WGWolfmedDentWound", 100), Is.Not.Null);
            s.Consciousness.Refresh(body);
            var vitals = s.Vitals(body);
            Assert.That(vitals.Trauma, Is.EqualTo(194f / 195f).Within(0.0001f));
            var arm = s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var pain = SEntMan.System<PainSystem>();
            Assert.That(pain.SetPain(arm, 40), Is.True);
            var panel = SEntMan.System<WGChassisPanelSystem>();
            Assert.That(panel.TryReboot(body, body), Is.True);

            // Crossing the threshold during startup must prevent the reset from clearing sensor load.
            wounds.ChangeSeverity(head!.Value, 1);
            panel.FinishReboot(body);
            Assert.That(vitals.TraumaLocked, Is.True);
            Assert.That(vitals.Reading.Condition, Is.EqualTo(WolfmedCondition.Offline));
            Assert.That(pain.GetPain(arm).Float(), Is.EqualTo(40f));
        });

    [Test]
    public Task WorseWoundCannotWakePatient() =>
        WithPatient("MobHuman", (s, body, _) =>
        {
            var torso = s.Part(body, BodyPartType.Torso);
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.CreateOrMergeWound(torso, "BluntWound", 200), Is.Not.Null);
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).TraumaLocked, Is.True);

            var crush = wounds.CreateOrMergeWound(torso, "BluntWound", 20);
            Assert.That(crush, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<WoundComponent>(crush!.Value).Prototype.Id,
                Is.EqualTo("WGWolfmedCrushInjuryWound"));
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).TraumaLocked, Is.True);
            wounds.TreatWound(crush.Value, 50);
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).TraumaLocked, Is.False);

            var severity = SEntMan.GetComponent<WoundComponent>(crush.Value).Severity;
            wounds.ChangeSeverity(crush.Value, 5 - severity);
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).Trauma, Is.Positive, "a promoted wound still carries trauma at severity five");
            wounds.CloseWound(crush.Value);
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).Trauma, Is.Zero);
        });

    [Test]
    public Task ArmorAndAnalgesicCannotPreventPainDown() =>
        WithPatient("MobHuman", (s, body, coords) =>
        {
            var suit = SEntMan.SpawnAtPosition("ClothingOuterHardsuitUsspM10", coords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, suit, "outerClothing", force: true));
            var pain = SEntMan.System<PainSystem>();
            SEntMan.System<WolfmedPainReliefSystem>().AddDose(body, "weak", WolfmedPainReliefTier.Weak,
                20, TimeSpan.FromSeconds(30), 0);
            pain.SetPain(s.Part(body, BodyPartType.Torso), 100);
            pain.SetPain(s.Part(body, BodyPartType.Head), 60);
            s.Consciousness.Refresh(body);
            Assert.That(s.State(body), Is.EqualTo(WolfmedConsciousness.Downed));
            Assert.That(s.Vitals(body).Reading.Reserve, Is.Zero);
        });

    /// <summary>Isolation mutes pain but cannot conceal a broken chassis from the structural check.</summary>
    [Test]
    public Task IsolatedLimbStillCounts() =>
        WithPatient("MobIPC", (s, body, _) =>
        {
            var arm = s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.CreateOrMergeWound(arm, "WGWolfmedDentWound", 80), Is.Not.Null);
            s.Consciousness.Refresh(body);
            var before = s.Vitals(body).Trauma;
            Assert.That(before, Is.Positive);
            Assert.That(SEntMan.System<WGChassisIsolationSystem>().TryIsolate(arm), Is.True);
            s.Consciousness.Refresh(body);
            Assert.That(s.Vitals(body).Trauma, Is.EqualTo(before).Within(0.001f));
        });

    /// <summary>A worn frame takes longer to boot after each overload and eventually needs repair.</summary>
    [Test]
    public async Task RepeatedOverloadNeedsRepair()
    {
        var map = await CreateTestMap();
        var s = new WolfmedScenario(SEntMan);
        EntityUid body = default;
        EntityUid head = default;
        EntityUid torso = default;
        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAtPosition("MobIPC", map.GridCoords);
            var wounds = SEntMan.System<WoundSystem>();
            head = s.Part(body, BodyPartType.Head);
            torso = s.Part(body, BodyPartType.Torso);
            Assert.That(wounds.CreateOrMergeWound(head, "WGWolfmedDentWound", 70), Is.Not.Null);
            Assert.That(wounds.CreateOrMergeWound(torso, "WGWolfmedDentWound", 70), Is.Not.Null);
        });

        var previous = 10d;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await Server.WaitAssertion(() =>
            {
                var pain = SEntMan.System<PainSystem>();
                pain.SetPain(torso, 135);
                pain.SetPain(head, 135);
                s.Consciousness.Refresh(body);
                var comp = s.Vitals(body);
                Assert.That(comp.Overloads, Is.EqualTo(attempt));
                Assert.That(comp.TraumaLocked, Is.EqualTo(attempt == 3));
                if (attempt < 3)
                {
                    Assert.That(comp.Reading.Condition, Is.EqualTo(WolfmedCondition.Rebooting));
                    var duration = (comp.PainFaintUntil!.Value - comp.PainFaintStart!.Value).TotalSeconds;
                    Assert.That(duration, Is.GreaterThan(previous));
                    previous = duration;
                }
                else
                {
                    Assert.That(comp.Reading.Condition, Is.EqualTo(WolfmedCondition.Offline));
                    Assert.That(s.Consciousness.GetWakeWindow(body), Is.Null);
                }
            });
            if (attempt < 3)
                await RunSeconds(32);
        }
    }

    [Test]
    public async Task StimCannotRenewDuringContinuousExposure()
    {
        var map = await CreateTestMap();
        var body = EntityUid.Invalid;
        await Server.WaitPost(() => body = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords));
        for (var second = 0; second <= 32; second++)
        {
            await Server.WaitAssertion(() =>
            {
                var relief = SEntMan.System<WolfmedPainReliefSystem>();
                relief.AddDose(body, "stim", WolfmedPainReliefTier.Emergency, 0, TimeSpan.FromSeconds(15), 0);
                if (second == 0)
                    Assert.That(relief.LiftsUnconscious(body), Is.True);
                if (second == 18)
                    Assert.That(relief.InCrash(body), Is.True);
                if (second == 32)
                    Assert.That(relief.LiftsUnconscious(body), Is.False);
            });
            await RunSeconds(1);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public Task FireNeedsFreshInjuryToExtendOrRestartFaint(bool duringFaint) =>
        WithPatient("MobHuman", (s, body, _) =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var torso = s.Part(body, BodyPartType.Torso);
            var bruise = wounds.CreateOrMergeWound(torso, "BluntWound", 20);
            Assert.That(bruise, Is.Not.Null);
            SEntMan.System<FlammableSystem>().SetFireStacks(body, 5, ignite: true);
            var pain = SEntMan.System<PainSystem>();
            pain.SetPain(torso, 100);
            pain.SetPain(s.Part(body, BodyPartType.Head), 100);
            var vitals = s.Vitals(body);
            Assert.That(vitals.PainFaintUntil, Is.Not.Null);

            // Exercise the active timer and its cooldown without advancing the fire simulation.
            vitals.PainFaintStart = SGameTiming.CurTime - TimeSpan.FromSeconds(1);
            if (!duringFaint)
            {
                vitals.PainFaintUntil = SGameTiming.CurTime;
                s.Consciousness.Refresh(body);
                Assert.That(vitals.PainFaintUntil, Is.Null);
                Assert.That(vitals.PainFaintCooldownUntil, Is.GreaterThan(SGameTiming.CurTime));
            }

            var deadline = vitals.PainFaintUntil;
            var trauma = vitals.Trauma;
            s.SetBlood(body, 0.9f);
            pain.SetPain(s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Left), 60);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.Trauma, Is.GreaterThan(trauma));
            Assert.That(vitals.PainFaintUntil, Is.EqualTo(deadline));

            wounds.ChangeSeverity(bruise!.Value, 10);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.PainFaintUntil, Is.GreaterThan(deadline ?? SGameTiming.CurTime));
        });

    /// <summary>A fire going out neither extends a faint nor starts another after waking; a new wound still does it.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public Task FireGoingOutIsNoFreshInjury(bool duringFaint) =>
        WithPatient("MobHuman", (s, body, _) =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var flammable = SEntMan.System<FlammableSystem>();
            var pain = SEntMan.System<PainSystem>();
            var torso = s.Part(body, BodyPartType.Torso);
            var bruise = wounds.CreateOrMergeWound(torso, "BluntWound", 20);
            Assert.That(bruise, Is.Not.Null);
            flammable.SetFireStacks(body, 5, ignite: true);
            pain.SetPain(torso, 100);
            pain.SetPain(s.Part(body, BodyPartType.Head), 100);
            var vitals = s.Vitals(body);
            Assert.That(vitals.PainFaintUntil, Is.Not.Null);

            vitals.PainFaintStart = SGameTiming.CurTime - TimeSpan.FromSeconds(1);
            if (!duringFaint)
            {
                vitals.PainFaintUntil = SGameTiming.CurTime;
                s.Consciousness.Refresh(body);
                Assert.That(vitals.PainFaintUntil, Is.Null);
            }

            var deadline = vitals.PainFaintUntil;
            pain.SetPain(s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Left), 60);
            s.Consciousness.Refresh(body);
            flammable.Extinguish(body);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.PainFaintUntil, Is.EqualTo(deadline), "The fire going out counted as an injury.");

            wounds.ChangeSeverity(bruise!.Value, 10);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.PainFaintUntil, Is.GreaterThan(deadline ?? SGameTiming.CurTime), "A new wound no longer faints.");
        });

    /// <summary>
    /// A fire's last hit puts a settled burn's pain back up to its floor just after the fire is out. That neither extends
    /// a faint nor starts another; pain from something new still does.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public Task BurnPainReturningAfterTheFireIsNoFreshInjury(bool duringFaint) =>
        WithPatient("MobHuman", (s, body, _) =>
        {
            var flammable = SEntMan.System<FlammableSystem>();
            var pain = SEntMan.System<PainSystem>();
            var torso = s.Part(body, BodyPartType.Torso);
            Assert.That(SEntMan.System<WoundSystem>().CreateOrMergeWound(torso, "BurnWound", 100), Is.Not.Null);
            flammable.SetFireStacks(body, 5, ignite: true);
            // The torso's burn has settled well under the floor it holds.
            pain.SetPain(torso, 40);
            pain.SetPain(s.Part(body, BodyPartType.Head), 120);
            pain.SetPain(s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Right), 60);
            // The body's own pain is at its cap by now, so the arm's doesn't have it checked again.
            s.Consciousness.Refresh(body);
            var vitals = s.Vitals(body);
            Assert.That(vitals.PainFaintUntil, Is.Not.Null);

            vitals.PainFaintStart = SGameTiming.CurTime - TimeSpan.FromSeconds(1);
            if (!duringFaint)
            {
                vitals.PainFaintUntil = SGameTiming.CurTime;
                s.Consciousness.Refresh(body);
                Assert.That(vitals.PainFaintUntil, Is.Null);
            }

            var deadline = vitals.PainFaintUntil;
            flammable.Extinguish(body);
            s.Consciousness.Refresh(body);
            var before = s.Consciousness.GetUncappedPain(body);
            pain.RecoverPain(torso, 1f);
            s.Consciousness.Refresh(body);
            Assert.That(s.Consciousness.GetUncappedPain(body) - before, Is.GreaterThan(40f), "The burn's pain did not come back.");
            Assert.That(vitals.PainFaintUntil, Is.EqualTo(deadline), "Pain the fire left counted as an injury.");

            pain.SetPain(s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Left), 60);
            s.Consciousness.Refresh(body);
            Assert.That(vitals.PainFaintUntil, Is.GreaterThan(deadline ?? SGameTiming.CurTime), "New pain no longer faints.");
        });

    [Test]
    public async Task RecoveryEndsBeforeNextRegularPoll()
    {
        var map = await CreateTestMap();
        var body = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var s = new WolfmedScenario(SEntMan);
            body = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            s.Consciousness.SetExternalPressure(body, "test", 1f);
            s.Consciousness.SetExternalPressure(body, "test", 0f);
            Assert.That(s.State(body), Is.EqualTo(WolfmedConsciousness.Up));
            Assert.That(SEntMan.HasComponent<WolfmedRecoveringComponent>(body), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var vitals = SEntMan.GetComponent<WolfmedConsciousnessComponent>(body);
            Assert.That(vitals.NextEvaluation, Is.LessThanOrEqualTo(vitals.RecoveryUntil));
            Assert.That(SEntMan.HasComponent<WolfmedRecoveringComponent>(body), Is.True);
        });
        await RunSeconds(1.1f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<WolfmedRecoveringComponent>(body), Is.False));
    }

    [Test]
    public Task BlockerHidesWakeTimerUntilCleared() =>
        WithPatient("MobHuman", (s, body, _) =>
        {
            Assert.That(s.Consciousness.StartHeadBlow(body), Is.True);
            var vitals = s.Vitals(body);
            var window = s.Consciousness.GetWakeWindow(body);
            Assert.That(window, Is.Not.Null);

            // Within the release band, the extra pressure blocks waking without replacing the primary cause.
            s.Consciousness.SetExternalPressure(body, "test", 0.95f);
            Assert.That(vitals.Cause, Is.EqualTo(WolfmedCause.HeadBlow));
            Assert.That(vitals.Reading.Condition, Is.EqualTo(WolfmedCondition.Incapacitated));
            Assert.That(s.Consciousness.GetWakeWindow(body), Is.Null);

            s.Consciousness.SetExternalPressure(body, "test", 0f);
            Assert.That(vitals.Reading.Condition, Is.EqualTo(WolfmedCondition.KnockedOut));
            Assert.That(s.Consciousness.GetWakeWindow(body), Is.EqualTo(window));
        });

    [Test]
    public Task SensorModesRoundTrip() =>
        WithPatient("MobHuman", (s, body, coords) =>
        {
            var uniform = SEntMan.SpawnAtPosition("ClothingUniformJumpsuitColorGrey", coords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, uniform, "jumpsuit", force: true));
            var sensor = SEntMan.GetComponent<SuitSensorComponent>(uniform);
            var sensors = SEntMan.System<SuitSensorSystem>();
            s.SetBlood(body, 0.45f);
            foreach (var mode in Enum.GetValues<SuitSensorMode>())
            {
                sensors.SetSensor((uniform, sensor), mode);
                var status = sensors.GetSensorState(uniform);
                if (mode == SuitSensorMode.SensorOff)
                {
                    Assert.That(status, Is.Null);
                    continue;
                }

                Assert.That(status, Is.Not.Null);
                var packet = sensors.SuitSensorToPacket(status!);
                var decoded = sensors.PacketToSuitSensor(packet)!;
                Assert.That(decoded.IsAlive, Is.True);
                Assert.That(decoded.Coordinates.HasValue, Is.EqualTo(mode == SuitSensorMode.SensorCords));
                if (mode == SuitSensorMode.SensorBinary)
                {
                    Assert.That(packet.ContainsKey(SuitSensorConstants.NET_WOLFMED), Is.False);
                    Assert.That(decoded.DamagePercentage, Is.Null);
                }
                else
                {
                    Assert.That(decoded.Reading?.Condition, Is.EqualTo(WolfmedCondition.Downed));
                    Assert.That(decoded.Reading?.Cause, Is.EqualTo(WolfmedCause.Blood));
                    Assert.That(decoded.DamagePercentage, Is.EqualTo(1f));
                }
            }
        });

    /// <summary>Every state has a distinct silhouette, even with color removed.</summary>
    [Test]
    public async Task MeterStates()
    {
        var marks = new HashSet<string>();
        foreach (var state in Enum.GetValues<WolfmedCondition>())
        {
            using var image = WolfmedMeter.Render(state, 0, false);
            var mark = new System.Text.StringBuilder();
            for (var y = 2; y <= 6; y++)
            for (var x = 12; x <= 16; x++)
                mark.Append(image[x, y].R == 255 && image[x, y].G == 255 && image[x, y].B == 255 ? '#' : '.');

            Assert.That(marks.Add(mark.ToString()), Is.True, state.ToString());
        }

        Assert.That(WolfmedMeter.Fill(0), Is.Zero);
        Assert.That(WolfmedMeter.Fill(1), Is.EqualTo(1));
        Assert.That(WolfmedMeter.Fill(100), Is.EqualTo(16));

        await Client.WaitAssertion(() =>
        {
            var meters = CEntMan.System<WolfmedMeterSystem>();
            foreach (var state in Enum.GetValues<WolfmedCondition>())
            {
                var reading = new WolfmedReading(state, state switch
                {
                    WolfmedCondition.Functional => 100,
                    WolfmedCondition.Wounded => 70,
                    WolfmedCondition.Severe => 1,
                    _ => 0,
                });
                var texture = meters.Meter(reading);
                Assert.That(texture.Width, Is.EqualTo(WolfmedMeter.Width));
                Assert.That(texture.Height, Is.EqualTo(WolfmedMeter.Height));
                Assert.That(meters.Meter(reading), Is.SameAs(texture));
            }
        });
    }

    /// <summary>Sample twelve impacts and a minute of recovery. The fluid control isolates delayed failure.</summary>
    [TestCase("Blunt")]
    [TestCase("Piercing")]
    [TestCase("Heat")]
    [TestCase("Mixed")]
    public async Task CombatTimings(string exposure)
    {
        var map = await CreateTestMap();
        var s = new WolfmedScenario(SEntMan);
        var cases = new Dictionary<EntityUid, Sample>();
        const string military = "ClothingOuterHardsuitUsspM10";
        EntityUid extraHit = default;
        EntityUid refilled = default;
        EntityUid untreated = default;
        await Server.WaitAssertion(() =>
        {
            s.KeepGrid(map.Grid);
            EntityUid Spawn(string species, string armor, string label)
            {
                var body = SEntMan.SpawnAtPosition(species, map.GridCoords);
                cases.Add(body, new Sample($"{exposure} {species} {armor} {label}"));
                if (armor != "")
                {
                    var suit = SEntMan.SpawnAtPosition(armor, map.GridCoords);
                    Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, suit, "outerClothing", force: true));
                }
                return body;
            }

            if (exposure == "Blunt")
            {
                untreated = Spawn("MobSynth", military, "fluid loss");
                refilled = Spawn("MobSynth", military, "fluid control");
                extraHit = Spawn("MobSynth", military, "extra impact");
            }

            foreach (var species in new[] { "MobHuman", "MobIPC", "MobSynth" })
            foreach (var armor in new[] { "", "ClothingOuterHardsuitEngineering", military })
            {
                Spawn(species, armor, "None");

                if (species != "MobHuman" || exposure != "Blunt")
                    continue;

                var relief = SEntMan.System<WolfmedPainReliefSystem>();
                foreach (var tier in new[] { WolfmedPainReliefTier.Strong, WolfmedPainReliefTier.Emergency })
                    relief.AddDose(Spawn(species, armor, tier.ToString()), "benchmark", tier,
                        tier == WolfmedPainReliefTier.Strong ? 55 : 0, TimeSpan.FromSeconds(15), 0);
            }
        });

        for (var second = 1; second <= 72; second++)
        {
            await RunSeconds(1);
            await Server.WaitPost(() =>
            {
                foreach (var (body, sample) in cases)
                {
                    if (sample.Dead != null)
                        continue;
                    // Place the three M10 controls at 194.25 trauma, just below the chassis threshold.
                    var controlHit = second == 13 && (body == untreated || body == refilled || body == extraHit);
                    if ((second <= 12 || controlHit || second == 14 && body == extraHit) && SEntMan.EntityExists(body))
                    {
                        var hit = exposure == "Mixed" ? WolfmedScenario.Spec("Blunt", 10) +
                            WolfmedScenario.Spec("Piercing", 10) : WolfmedScenario.Spec(exposure, controlHit ? 25 : 20);
                        SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body,
                            s.Part(body, BodyPartType.Torso), hit);
                    }
                    if (!SEntMan.EntityExists(body) || SEntMan.System<MobStateSystem>().IsDead(body))
                    {
                        sample.Dead = second;
                        continue;
                    }
                    if (body == refilled && second > 12)
                        s.SetBlood(body, 1f);

                    var vitals = s.Vitals(body);
                    if (second == 14)
                    {
                        var torso = s.Part(body, BodyPartType.Torso);
                        sample.Damage = SEntMan.GetComponent<DamageableComponent>(torso).TotalDamage.Float();
                        sample.Reserve = vitals.Reading.Reserve;
                    }
                    if (vitals.State != WolfmedConsciousness.Up)
                        sample.Down ??= second;
                    else if (sample.Down != null)
                        sample.Recovered ??= second;
                    if (vitals.TraumaLocked)
                        sample.Incapacitated ??= second;
                    if (s.Life.InArrest(body))
                        sample.Arrest ??= second;
                }
            });
        }

        foreach (var sample in cases.Values)
        {
            TestContext.Out.WriteLine($"{sample.Name} down={sample.Down} trauma={sample.Incapacitated} " +
                                      $"arrest={sample.Arrest} dead={sample.Dead} up={sample.Recovered}");
        }
        Assert.That(cases.Values, Has.All.Matches<Sample>(sample => sample.Damage > 0 || sample.Dead <= 14));
        if (exposure == "Heat")
            Assert.That(cases.Values, Has.All.Matches<Sample>(sample => sample.Incapacitated == null));
        if (exposure != "Blunt")
            return;

        var patient = cases[untreated];
        var control = cases[refilled];
        Assert.Multiple(() =>
        {
            Assert.That(patient.Damage, Is.EqualTo(159f).Within(0.1f));
            Assert.That(control.Damage, Is.EqualTo(patient.Damage));
            Assert.That(patient.Reserve, Is.EqualTo(1), "an upright patient showed zero reserve");
            Assert.That(patient.Incapacitated, Is.InRange(25, 60), "expected delayed failure from fluid loss");
            Assert.That(patient.Recovered, Is.Null);
            Assert.That(cases[extraHit].Incapacitated, Is.InRange(14, 16), "a further impact should cross the threshold");
            Assert.That(control.Dead, Is.Null);
            Assert.That(control.Down, Is.Null, "the refilled chassis failed with unchanged wounds");
        });
    }

    private sealed class Sample(string name)
    {
        public readonly string Name = name;
        public float Damage;
        public byte Reserve;
        public int? Down, Incapacitated, Arrest, Dead, Recovered;
    }
}
