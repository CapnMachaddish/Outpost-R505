#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Systems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Surgery;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// What the staff's full heals leave behind, one state per test. Rejuvenate and Second Chance both end in
/// <see cref="RejuvenateSystem.PerformRejuvenate"/>, so what holds for it holds for both.
/// </summary>
/// <remarks>
/// Sepsis, dead tissue and tourniquets are in <see cref="WolfmedInfectionTest"/>, an arrest and organ damage in
/// <see cref="WolfmedBrainTest"/>, unconsciousness and pain in <see cref="WolfmedConsciousnessTest"/>, and a machine's
/// missing cell in the first playtest's scenarios.
/// </remarks>
[TestFixture]
[TestOf(typeof(RejuvenateSystem))]
public sealed class WolfmedFullHealTest : WolfmedGameTest
{
    private const string Human = "MobHuman";
    private const string CyberLeg = "SpeedLeftLeg";
    private const string Stuck = "WGFullHealTestDart";
    private static readonly ProtoId<ReagentPrototype> Poison = "Toxin";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGFullHealTestDart
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Fixtures
  - type: EmbeddableProjectile
";

    [TestCase("BoneFractureWound")]
    [TestCase("InternalBleedingWound")]
    [TestCase("SurgicalIncisionWound")]
    [TestCase("WGWolfmedClawLacerationWound")]
    public async Task HealTakesTheWound(string wound)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var arm = Part(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var wounds = SEntMan.System<WoundSystem>();
            wounds.CreateOrMergeWound(arm, wound, FixedPoint2.New(40));
            Assert.That(wounds.GetWounds(arm).Any(), Is.True, "Precondition: the arm is wounded.");

            Heal(body);
            Assert.That(wounds.GetWounds(arm).Any(), Is.False);
        });
    }

    [Test]
    public async Task HealClosesAnOpenSurgery()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var torso = Part(body, BodyPartType.Torso);
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            SEntMan.EnsureComponent<InternalBleedersClampedComponent>(torso);
            SEntMan.EnsureComponent<RibcageSawedComponent>(torso);
            SEntMan.EnsureComponent<RibcageOpenComponent>(torso);
            SEntMan.EnsureComponent<BodyPartSawedComponent>(torso);
            SEntMan.EnsureComponent<BodyPartReattachedComponent>(torso);
            SEntMan.EnsureComponent<WolfmedServicePanelOpenComponent>(torso);
            SEntMan.EnsureComponent<WolfmedSurgeryProgressComponent>(torso);

            Heal(body);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<SkinRetractedComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<BleedersClampedComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<InternalBleedersClampedComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<RibcageSawedComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<RibcageOpenComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<BodyPartSawedComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<BodyPartReattachedComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<WolfmedServicePanelOpenComponent>(torso), Is.False);
                Assert.That(SEntMan.HasComponent<WolfmedSurgeryProgressComponent>(torso), Is.False);
            });
        });
    }

    /// <summary>Poison in the blood went before; poison still in the stomach was digested after the heal.</summary>
    [Test]
    public async Task HealEmptiesBloodAndStomach()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var stomach = SEntMan.System<SharedBodySystem>().GetBodyOrgans(body)
                .First(organ => SEntMan.HasComponent<StomachComponent>(organ.Id)).Id;

            Assert.That(solutions.TryGetSolution(stomach, StomachSystem.DefaultSolutionName, out var eaten, out var contents), Is.True);
            Assert.That(solutions.TryAddReagent(eaten!.Value, Poison, FixedPoint2.New(5)), Is.True);
            Assert.That(solutions.TryGetSolution(body, BloodstreamComponent.DefaultChemicalsSolutionName, out var blood, out var chemicals), Is.True);
            Assert.That(solutions.TryAddReagent(blood!.Value, Poison, FixedPoint2.New(5)), Is.True);

            Heal(body);

            Assert.Multiple(() =>
            {
                Assert.That(contents!.Volume, Is.EqualTo(FixedPoint2.Zero), "The stomach kept the poison.");
                Assert.That(chemicals!.Volume, Is.EqualTo(FixedPoint2.Zero), "The blood kept the poison.");
            });
        });
    }

    /// <summary>A shrine or a Coda bed heals too, but it doesn't empty the stomach or end a surgery.</summary>
    [Test]
    public async Task AHealInTheGameLeavesTheStomachAndTheSurgery()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var stomach = SEntMan.System<SharedBodySystem>().GetBodyOrgans(body)
                .First(organ => SEntMan.HasComponent<StomachComponent>(organ.Id)).Id;
            Assert.That(solutions.TryGetSolution(stomach, StomachSystem.DefaultSolutionName, out var eaten, out var contents), Is.True);
            Assert.That(solutions.TryAddReagent(eaten!.Value, Poison, FixedPoint2.New(5)), Is.True);
            var torso = Part(body, BodyPartType.Torso);
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);

            SEntMan.System<RejuvenateSystem>().PerformRejuvenate(body, staff: false);

            Assert.Multiple(() =>
            {
                Assert.That(contents!.Volume, Is.EqualTo(FixedPoint2.New(5)));
                Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(torso), Is.True);
            });
        });
    }

    [Test]
    public async Task HealFillsTheBlood()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var bloodstream = SEntMan.System<BloodstreamSystem>();
            for (var step = 0; step < 200 && bloodstream.GetBloodLevelPercentage(body) > 0.4f; step++)
                bloodstream.TryModifyBloodLevel(body, FixedPoint2.New(-10));

            Heal(body);
            Assert.That(bloodstream.GetBloodLevelPercentage(body), Is.EqualTo(1f).Within(0.01f));
        });
    }

    [Test]
    public async Task HealGivesTheBreathBack()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var respirator = SEntMan.GetComponent<RespiratorComponent>(body);
            SEntMan.System<RespiratorSystem>().UpdateSaturation(body, -100f, respirator);
            SEntMan.EnsureComponent<WolfmedDefibStreakComponent>(body);
            SEntMan.EnsureComponent<WolfmedMarrowLossComponent>(body);

            Heal(body);

            Assert.Multiple(() =>
            {
                Assert.That(respirator.Saturation, Is.EqualTo(respirator.MaxSaturation));
                Assert.That(SEntMan.HasComponent<WolfmedDefibStreakComponent>(body), Is.False);
                Assert.That(SEntMan.HasComponent<WolfmedMarrowLossComponent>(body), Is.False);
            });
        });
    }

    /// <summary>What is stuck in the body falls out; it is an entity of its own, not a wound.</summary>
    [Test]
    public async Task HealDropsWhatIsStuckInTheBody()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var dart = SEntMan.SpawnAttachedTo(Stuck, map.GridCoords);
            var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(dart);
            SEntMan.EventBus.RaiseLocalEvent(dart, new ThrowDoHitEvent(dart, body, thrown));
            var embedded = SEntMan.GetComponent<EmbeddableProjectileComponent>(dart);
            Assert.That(embedded.EmbeddedIntoUid, Is.EqualTo(body), "Precondition: the dart is stuck.");

            Heal(body);

            Assert.Multiple(() =>
            {
                Assert.That(embedded.EmbeddedIntoUid, Is.Null);
                Assert.That(SEntMan.GetComponent<TransformComponent>(dart).ParentUid, Is.Not.EqualTo(body));
            });
        });
    }

    /// <summary>The pulse switches the limb off, not the body, so the body's own heal never reached it.</summary>
    [Test]
    public async Task HealSwitchesAShockedLimbBackOn()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var graph = SEntMan.System<SharedBodySystem>();
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var torso = Part(body, BodyPartType.Torso);
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(Part(body, BodyPartType.Leg, BodyPartSymmetry.Left)), Is.True);
            var leg = SEntMan.SpawnAttachedTo(CyberLeg, map.GridCoords);
            Assert.That(graph.AttachPart(torso, "left leg", leg), Is.True);

            SEntMan.System<SharedEmpSystem>().DoEmpEffects(leg, 100f, System.TimeSpan.FromMinutes(5));
            var cybernetics = SEntMan.GetComponent<CyberneticsComponent>(leg);
            Assert.That(cybernetics.Disabled, Is.True, "Precondition: the pulse reached the leg.");

            Heal(body);

            Assert.Multiple(() =>
            {
                Assert.That(cybernetics.Disabled, Is.False);
                Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(leg), Is.False);
                Assert.That(SEntMan.GetComponent<BodyPartComponent>(leg).Body, Is.EqualTo(body), "A fitted limb stays fitted.");
            });
        });
    }

    /// <summary>The standard surgery's last step would switch the limb on; the heal does it when it closes the surgery.</summary>
    [Test]
    public async Task HealSwitchesOnALimbThatWasntSealedYet()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            var arm = Part(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var off = new BodyPartEnableChangedEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(arm, ref off);
            SEntMan.EnsureComponent<BodyPartReattachedComponent>(arm);

            Heal(body);
            Assert.That(SEntMan.GetComponent<BodyPartComponent>(arm).Enabled, Is.True);
        });
    }

    /// <summary>A dead body with a lost arm, a lost organ and damage past an arm's cap comes back whole and alive.</summary>
    [Test]
    public async Task HealRestoresADeadBrokenBody()
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        var parts = 0;
        var organs = 0;
        await Server.WaitAssertion(() =>
        {
            var graph = SEntMan.System<SharedBodySystem>();
            body = SEntMan.SpawnAttachedTo(Human, map.GridCoords);
            parts = graph.GetBodyChildren(body).Count();
            organs = graph.GetBodyOrgans(body).Count();

            var arm = Part(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(arm), Is.True);
            var stomach = graph.GetBodyOrgans(body).First(organ => SEntMan.HasComponent<StomachComponent>(organ.Id));
            Assert.That(graph.RemoveOrgan(stomach.Id, stomach.Component), Is.True);
            var other = Part(body, BodyPartType.Arm, BodyPartSymmetry.Right);
            SEntMan.System<WolfmedBodyPartSystem>().AddOverflow(other, new DamageSpecifier
            {
                DamageDict = new Dictionary<string, FixedPoint2> { ["Slash"] = FixedPoint2.New(30) },
            });
            SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);

            Heal(body);
            Assert.That(SEntMan.HasComponent<WolfmedPartOverflowComponent>(other), Is.False);
        });

        // Consciousness reads the healed body on its next step.
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            var graph = SEntMan.System<SharedBodySystem>();
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<MobStateSystem>().IsAlive(body), Is.True);
                Assert.That(graph.GetBodyChildren(body).Count(), Is.EqualTo(parts), "Every limb is back.");
                Assert.That(graph.GetBodyOrgans(body).Count(), Is.EqualTo(organs), "Every organ is back.");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(body).TotalDamage, Is.EqualTo(FixedPoint2.Zero));
            });
        });
    }

    private void Heal(EntityUid body) => SEntMan.System<RejuvenateSystem>().PerformRejuvenate(body);

    private EntityUid Part(EntityUid body, BodyPartType type, BodyPartSymmetry symmetry = BodyPartSymmetry.None)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildren(body)
            .Single(part => part.Component.PartType == type && part.Component.Symmetry == symmetry)
            .Id;
    }
}