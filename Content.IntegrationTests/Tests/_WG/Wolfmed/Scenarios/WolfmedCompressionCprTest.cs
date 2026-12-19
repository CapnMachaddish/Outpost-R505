#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Medical.CPR;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Verbs;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;

/// <summary>
/// CPR with no lungs at one end is chest compressions alone: every species gives it, a body with a heart and no lungs
/// takes it, and a machine does not. The shipped clocks, nothing pinned: compressions halve the arrest drain and hold
/// the brain at 0.25, under the damage line, so brain death is about 29 minutes from a full brain against about 7.5
/// with no hands on the chest, and a drain of the airway keeps its rate under them.
/// </summary>
[TestFixture]
[TestOf(typeof(WolfmedRevivalSystem))]
public sealed class WolfmedCompressionCprTest : WolfmedGameTest
{
    private const string Human = "MobHuman";
    private const string Shadekin = "MobShadekin";
    private const string Ipc = "MobIPC";
    private const string Synth = "MobSynth";
    private const string Skeleton = "MobSkeletonPerson";

    /// <summary>Species entries that are animals or a chassis picker, left without the verb on purpose.</summary>
    private static readonly string[] LeftOut = { "Monkey", "Kobold", "Cyborg" };

    /// <summary>One body per prototype in a room with air, or without.</summary>
    private async Task<(WolfmedScenario Scenario, EntityUid[] Bodies)> Ward(bool air, params string[] prototypes)
    {
        var map = await CreateTestMap();
        var s = new WolfmedScenario(SEntMan);
        var bodies = new EntityUid[prototypes.Length];

        await Server.WaitPost(() =>
        {
            s.SetAir(map.MapUid, air);
            s.KeepGrid(map.Grid);
            for (var i = 0; i < prototypes.Length; i++)
            {
                bodies[i] = SEntMan.SpawnAttachedTo(prototypes[i], map.GridCoords);
            }
        });
        await RunSeconds(2);
        return (s, bodies);
    }

    [Test]
    public async Task EverySpeciesGivesCprTest()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var training = SEntMan.ComponentFactory.GetComponentName(typeof(CPRTrainingComponent));
            Assert.Multiple(() =>
            {
                foreach (var species in prototypes.EnumeratePrototypes<SpeciesPrototype>())
                {
                    if (LeftOut.Contains(species.ID))
                        continue;

                    Assert.That(prototypes.Index<EntityPrototype>(species.Prototype).Components.ContainsKey(training),
                        $"{species.ID} ({species.Prototype}) cannot give CPR.");
                }
            });
        });
    }

    [Test]
    public async Task LungsDecideWhatCprIsWorthTest()
    {
        var (s, bodies) = await Ward(true, Human, Human, Shadekin, Shadekin, Ipc, Synth, Skeleton, Human);
        var (human, other, shadekin, kin, ipc, synth, skeleton, synthetic) =
            (bodies[0], bodies[1], bodies[2], bodies[3], bodies[4], bodies[5], bodies[6], bodies[7]);

        await Server.WaitPost(() => SEntMan.System<SharedHumanoidAppearanceSystem>()
            .LoadProfile(synthetic, HumanoidCharacterProfile.RandomWithSpecies("Human").WithBiotype(WGBiotype.Synthetic)));
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            WolfmedCprKind Kind(EntityUid rescuer, EntityUid patient) => s.Revival.GetCprKind(rescuer, patient);
            Assert.Multiple(() =>
            {
                Assert.That(Kind(other, human), Is.EqualTo(WolfmedCprKind.Full));

                // No lungs in the rescuer: no breaths to give.
                Assert.That(Kind(shadekin, human), Is.EqualTo(WolfmedCprKind.Compressions));
                Assert.That(Kind(ipc, human), Is.EqualTo(WolfmedCprKind.Compressions));
                Assert.That(Kind(synth, human), Is.EqualTo(WolfmedCprKind.Compressions));
                Assert.That(Kind(skeleton, human), Is.EqualTo(WolfmedCprKind.Compressions));
                Assert.That(Kind(synthetic, human), Is.EqualTo(WolfmedCprKind.Compressions));
                Assert.That(SEntMan.HasComponent<CPRTrainingComponent>(synthetic), "a synthetic body lost the CPR verb.");

                // No lungs in the patient: a heart is still a heart.
                Assert.That(Kind(human, shadekin), Is.EqualTo(WolfmedCprKind.Compressions));
                Assert.That(Kind(kin, shadekin), Is.EqualTo(WolfmedCprKind.Compressions));

                // No lungs and no brain on the oxygen clock: nothing for hands to do.
                Assert.That(Kind(human, ipc), Is.EqualTo(WolfmedCprKind.None));
                Assert.That(Kind(human, synth), Is.EqualTo(WolfmedCprKind.None));
                Assert.That(Kind(human, synthetic), Is.EqualTo(WolfmedCprKind.None));
                Assert.That(Kind(human, skeleton), Is.EqualTo(WolfmedCprKind.None));
            });
        });
    }

    [TestCase(Human)]
    [TestCase(Shadekin)]
    public async Task CompressionsHoldTheBrainUnderTheLineTest(string prototype)
    {
        var (s, bodies) = await Ward(true, prototype);
        var body = bodies[0];

        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.StartArrest(body, "oxygen"), Is.True);
            Assert.That(s.Revival.StartCpr(body, TimeSpan.FromMinutes(60), breaths: false), Is.True);
            Assert.That(s.Life.InCpr(body) && !s.Life.InCprWithBreaths(body), "the compressions came with breaths.");
            var brain = s.Life.GetBrainOrgan(body);
            Assert.That(brain, Is.Not.Null);
            var whole = brain!.Value.Comp.Health;

            // Half the drain: twice as long to the damage line as a bare arrest's 108 s.
            var toLine = s.Advance(body, 900, _ => s.Life.GetOxygenation(body) < 0.4f);
            var toHold = toLine + s.Advance(body, 900, _ => s.Life.GetOxygenation(body) <= 0.2501f);
            s.Advance(body, 120);
            Assert.Multiple(() =>
            {
                Assert.That(toLine, Is.InRange(205, 228), "compressions did not halve the arrest drain.");
                Assert.That(s.Life.GetOxygenation(body), Is.EqualTo(0.25f).Within(0.01f), "compressions did not hold the brain at 0.25.");
                Assert.That(brain.Value.Comp.Health, Is.LessThan(whole), "a brain held under the damage line lost nothing.");
                Assert.That(s.Life.GetBrainDeathSeconds(body), Is.Not.Null, "the analyzer has no countdown under compressions alone.");
                Assert.That(s.Life.InArrest(body), Is.True, "compressions restarted the heart.");
            });

            // The analyzer's countdown is the brain's own clock: tissue goes a hundredth at a time, and an estimate
            // that summed the unrounded loss said 17 minutes of the 29 (review of 2026-12-02).
            var estimate = s.Life.GetBrainDeathSeconds(body)!.Value;
            var left = s.Advance(body, 3600, _ => s.Life.IsBrainDead(body));
            Assert.That(estimate, Is.EqualTo(left).Within(left * 0.05f), "the analyzer's brain-death estimate is not the time the brain had left.");
            var dead = toHold + 120 + left;
            TestContext.Out.WriteLine($"CompressionsHoldTheBrainUnderTheLineTest({prototype}): a {whole} brain, damage line at {toLine} s, " +
                                      $"the hold at {toHold} s, brain dead at {dead} s.");
            Assert.That(s.Life.IsBrainDead(body), Is.True, "the brain never died under compressions alone.");
            Assert.That(dead, Is.InRange(1650, 1850), "brain death under compressions alone is not about 29 minutes out.");
        });
    }

    [Test]
    public async Task CompressionsLeaveTheAirwayItsDrainTest()
    {
        var (s, bodies) = await Ward(false, Human);
        var body = bodies[0];

        var suffocating = false;
        for (var second = 0; second < 30 && !suffocating; second++)
        {
            await RunSeconds(1);
            await Server.WaitPost(() => suffocating = s.Breathing.IsSuffocating(body));
        }

        Assert.That(suffocating, Is.True, "the respirator never ran short.");

        await Server.WaitAssertion(() =>
        {
            // Past the point where suffocation drains at its full rate.
            var missing = 100f - s.Damage(body, "Asphyxiation").Float();
            if (missing > 0f)
                SEntMan.System<DamageableSystem>().TryChangeDamage(body, WolfmedScenario.Spec("Asphyxiation", missing), ignoreResistances: true);

            var brain = s.Life.GetBrain(body);
            Assert.That(brain, Is.Not.Null);
            var bare = s.Life.DrainRate(body, brain!.Value);
            Assert.That(bare, Is.GreaterThan(0f), "an airless room drains nothing.");

            Assert.That(s.Revival.StartCpr(body, TimeSpan.FromMinutes(10), breaths: false), Is.True);
            var pressed = s.Life.DrainRate(body, brain.Value);

            Assert.That(s.Revival.StartCpr(body, TimeSpan.FromMinutes(10)), Is.True);
            var breathed = s.Life.DrainRate(body, brain.Value);

            TestContext.Out.WriteLine($"CompressionsLeaveTheAirwayItsDrainTest: no air drains {bare}/s, {pressed}/s under compressions, " +
                                      $"{breathed}/s under CPR with breaths.");
            Assert.Multiple(() =>
            {
                Assert.That(pressed, Is.EqualTo(bare).Within(0.0001f), "chest compressions slowed a drain that is the airway's.");
                Assert.That(breathed, Is.EqualTo(0f), "rescue breaths did not answer for the airway.");
            });
        });
    }

    /// <summary>
    /// The lungs in the body decide, not the species. A human whose lungs a surgeon took out keeps the Respirator
    /// component, and still neither takes rescue breaths nor gives them (review of 2026-12-02: the rule read the
    /// component, so CPR with breaths answered for an airway that had no lungs behind it).
    /// </summary>
    [Test]
    public async Task LungsTakenOutLeaveCompressionsTest()
    {
        var (s, bodies) = await Ward(true, Human, Human, Human);
        var (whole, lungless, rescuer) = (bodies[0], bodies[1], bodies[2]);
        var mobState = SEntMan.System<MobStateSystem>();

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<SharedBodySystem>();
            var breathing = SEntMan.System<WolfmedBreathingSystem>();
            Assert.That(s.Revival.GetCprKind(rescuer, lungless), Is.EqualTo(WolfmedCprKind.Full), "a whole human is not given CPR with breaths.");

            var lungs = breathing.CollectLungs(lungless)!.ToList();
            Assert.That(lungs, Is.Not.Empty, "a human has no lungs to take out.");
            foreach (var lung in lungs)
            {
                Assert.That(body.RemoveOrgan(lung), "a lung would not come out.");
            }

            Assert.That(SEntMan.HasComponent<RespiratorComponent>(lungless),
                "taking the lungs out now takes the Respirator too; this test is about a body that keeps it.");
            Assert.Multiple(() =>
            {
                Assert.That(s.Revival.GetCprKind(rescuer, lungless), Is.EqualTo(WolfmedCprKind.Compressions),
                    "a patient with no lungs in the body is given rescue breaths.");
                Assert.That(s.Revival.GetCprKind(lungless, whole), Is.EqualTo(WolfmedCprKind.Compressions),
                    "a rescuer with no lungs in the body gives rescue breaths.");
            });

            Assert.That(s.Life.StartArrest(lungless, "oxygen", atOnce: true), Is.True);
            s.Advance(lungless, 5);
            Assert.That(mobState.IsAlive(lungless), Is.False, "an arrested body is still up.");
            Press(rescuer, lungless);
        });

        // One cycle of the do-after: hands on the chest, and no breaths in it.
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.InCpr(lungless), Is.True, "the rescuer's hands did nothing.");
            Assert.That(s.Life.InCprWithBreaths(lungless), Is.False, "the verb gave rescue breaths to a body with no lungs.");
        });
    }

    /// <summary>
    /// Under compressions alone the airway's drain is not slowed, so it can come out on top of a drain that was the
    /// larger one before the hands halved it, and the hypoxia cause then names the airway's side: here ruined lungs
    /// over a stopped heart (review of 2026-12-02: the cause kept naming the drain that was largest unslowed).
    /// </summary>
    [Test]
    public async Task CompressionsNameTheDrainThatIsLeftTest()
    {
        var (s, bodies) = await Ward(true, Human);
        var body = bodies[0];

        await Server.WaitAssertion(() =>
        {
            var organs = SEntMan.System<OrganHealthSystem>();
            foreach (var lung in s.Breathing.CollectLungs(body)!.ToList())
            {
                var organ = SEntMan.GetComponent<WolfmedOrganComponent>(lung);
                organs.ChangeHealth((lung, organ), organ.MaxHealth * 0.05f - organ.Health);
            }

            Assert.That(s.Life.StartArrest(body, "oxygen", atOnce: true), Is.True);
            var brain = s.Life.GetBrain(body);
            Assert.That(brain, Is.Not.Null);

            var bare = s.Life.DrainRate(body, brain!.Value, out var bareSource);
            Assert.That(s.Revival.StartCpr(body, TimeSpan.FromMinutes(10), breaths: false), Is.True);
            var pressed = s.Life.DrainRate(body, brain.Value, out var pressedSource);
            Assert.That(s.Revival.StartCpr(body, TimeSpan.FromMinutes(10)), Is.True);
            s.Life.DrainRate(body, brain.Value, out var breathedSource);

            TestContext.Out.WriteLine($"CompressionsNameTheDrainThatIsLeftTest: {bare}/s ({bareSource}) bare, {pressed}/s ({pressedSource}) " +
                                      $"under compressions, {breathedSource} under CPR with breaths.");
            Assert.Multiple(() =>
            {
                Assert.That(bareSource, Is.Not.EqualTo(WolfmedCauseSource.Lungs), "the lungs outran the arrest before any hands; the test shows nothing.");
                Assert.That(pressed, Is.GreaterThan(bare * 0.5f + 0.0001f), "the lungs' drain did not come out over the halved arrest; the test shows nothing.");
                Assert.That(pressedSource, Is.EqualTo(WolfmedCauseSource.Lungs), "the cause does not name the drain compressions left standing.");
                Assert.That(breathedSource, Is.Not.EqualTo(WolfmedCauseSource.Lungs), "rescue breaths answer for the lungs, and the cause still names them.");
            });
        });
    }

    /// <summary>
    /// A patient who stops being one hands can help, here a Shadekin whose brain comes out mid-cycle, ends the CPR:
    /// nothing is marked on the body and the rescuer does not start another cycle (review of 2026-12-02).
    /// </summary>
    [Test]
    public async Task CprEndsWhenThePatientStopsQualifyingTest()
    {
        var (s, bodies) = await Ward(true, Shadekin, Human);
        var (patient, rescuer) = (bodies[0], bodies[1]);

        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.StartArrest(patient, "oxygen", atOnce: true), Is.True);
            s.Advance(patient, 5);
            Press(rescuer, patient);
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(rescuer), "the rescuer never started.");

            var brain = s.Life.GetBrainOrgan(patient);
            Assert.That(brain, Is.Not.Null);
            Assert.That(SEntMan.System<SharedBodySystem>().RemoveOrgan(brain!.Value.Owner), "the brain would not come out.");
            Assert.That(s.Revival.GetCprKind(rescuer, patient), Is.EqualTo(WolfmedCprKind.None));
        });

        // Past the end of the cycle that was running, and well into the next one had it repeated.
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.InCpr(patient), Is.False, "the cycle that ended on a body past help still marked it.");
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(rescuer), Is.False, "the rescuer went on to another cycle.");
        });
    }

    [Test]
    public async Task TheVerbGivesWhatTheRescuerHasTest()
    {
        var (s, bodies) = await Ward(true, Human, Ipc, Human);
        var (patient, ipc, human) = (bodies[0], bodies[1], bodies[2]);
        var mobState = SEntMan.System<MobStateSystem>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.StartArrest(patient, "oxygen", atOnce: true), Is.True);
            s.Advance(patient, 5);
            Assert.That(mobState.IsAlive(patient), Is.False, "an arrested body is still up.");
            Press(ipc, patient);
        });

        // One cycle of the do-after, and the next one is under way.
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.InCpr(patient), Is.True, "an IPC's hands did nothing.");
            Assert.That(s.Life.InCprWithBreaths(patient), Is.False, "an IPC gave rescue breaths.");
            Press(human, patient);
        });

        // A second rescuer with lungs brings the breaths; the first one's compressions do not take them away.
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(s.Life.InCprWithBreaths(patient), Is.True, "a rescuer with lungs gave no breaths.");
        });
    }

    private void Press(EntityUid rescuer, EntityUid patient)
    {
        var verbs = SEntMan.System<SharedVerbSystem>();
        var name = Server.ResolveDependency<ILocalizationManager>().GetString("cpr-verb");
        var verb = verbs.GetLocalVerbs(patient, rescuer, typeof(InnateVerb)).FirstOrDefault(v => v.Text == name);
        Assert.That(verb, Is.Not.Null, $"{SEntMan.ToPrettyString(rescuer)} has no CPR verb on the patient.");
        verbs.ExecuteVerb(verb!, rescuer, patient);
    }
}
