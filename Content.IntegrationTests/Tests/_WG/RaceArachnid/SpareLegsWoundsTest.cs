#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.RaceArachnid.SpareLegs;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceArachnid.SpareLegs;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Emp;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceArachnid;

/// <summary>The back limbs carry a body whose legs are really gone: cut off, broken, or cybernetic and out.</summary>
[TestFixture]
[TestOf(typeof(WGOnSpareLegsSystem))]
public sealed class SpareLegsWoundsTest : WolfmedGameTest
{
    private const float Run = MovementSpeedModifierComponent.DefaultBaseSprintSpeed;

    private float Speed(EntityUid body) => SEntMan.GetComponent<MovementSpeedModifierComponent>(body).CurrentSprintSpeed;

    private bool IsUp(EntityUid body) => SEntMan.HasComponent<WGOnSpareLegsComponent>(body) && !SEntMan.System<StandingStateSystem>().IsDown(body);

    private bool TryRise(EntityUid body) =>
        SEntMan.System<WGSpareLegsSystem>().TryRise((body, SEntMan.GetComponent<WGSpareLegsComponent>(body)));

    private EntityUid[] Legs(EntityUid body) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Leg).Select(leg => leg.Id).ToArray();

    /// <summary>A body that pain, blood and shock don't put down, so that only its legs can.</summary>
    private async Task<EntityUid> Tough()
    {
        await OverrideCVar(Side.Server, WolfmedCVars.TraumaThreshold, 600f);
        await OverrideCVar(Side.Server, WolfmedCVars.ConsciousnessPainDown, 0f);
        await OverrideCVar(Side.Server, WolfmedCVars.ConsciousnessPainOut, 0f);
        await OverrideCVar(Side.Server, WolfmedCVars.PainShockThreshold, 100000f);
        await OverrideCVar(Side.Server, WolfmedCVars.ConsciousnessBloodDown, 0.1f);
        await OverrideCVar(Side.Server, WolfmedCVars.ConsciousnessBloodOut, 0.05f);
        await OverrideCVar(Side.Server, WolfmedCVars.EmpPartDamage, 1f);
        var map = await CreateTestMap();
        EntityUid body = default;
        await Server.WaitPost(() => body = SEntMan.SpawnAttachedTo(ArachnidTestKit.Arachnid, map.GridCoords));
        await RunSeconds(2);
        return body;
    }

    /// <summary>Legs beaten until they switch off slow nobody who doesn't walk on them. A load does, to a floor.</summary>
    [Test]
    public async Task BrokenLegsDontSlowIt()
    {
        var body = await Tough();
        await Server.WaitPost(() =>
        {
            var scenario = new WolfmedScenario(SEntMan);
            var routing = SEntMan.System<WoundDamageRoutingSystem>();
            foreach (var side in new[] { BodyPartSymmetry.Left, BodyPartSymmetry.Right })
            {
                var leg = scenario.Part(body, BodyPartType.Leg, side);
                routing.TryApplyPartDamage(body, leg, WolfmedScenario.Spec("Blunt", 85), body);
                routing.TryApplyPartDamage(body, leg, WolfmedScenario.Spec("Blunt", 10), body);
            }
        });
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Legs(body).All(leg => !SEntMan.GetComponent<BodyPartComponent>(leg).Enabled), Is.True, "Precondition: a leg still works.");
            var total = SEntMan.GetComponent<DamageableComponent>(body).TotalDamage;
            Assert.That(total.Float(), Is.GreaterThan(80f), "Precondition: too little damage to slow it.");
            Assert.That(TryRise(body), Is.True);
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsUp(body), Is.True);
            Assert.That(Speed(body), Is.EqualTo(0.4f * Run).Within(0.05f), "its broken legs slow it");

            // Slowed to a tenth by something else, it still makes 30%.
            var burdened = new WolfmedSpeedFloorEvent(Run, Run, 0.1f, 0.1f, 0.1f, 0.1f);
            SEntMan.EventBus.RaiseLocalEvent(body, ref burdened);
            Assert.That(burdened.Sprint, Is.EqualTo(0.3f).Within(0.001f));
        });
    }

    [Test]
    public async Task SeveredLegsAndANewOne()
    {
        var body = await Tough();
        EntityUid leg = default;
        await Server.WaitAssertion(() =>
        {
            leg = new WolfmedScenario(SEntMan).Part(body, BodyPartType.Leg, BodyPartSymmetry.Left);
            foreach (var lost in Legs(body))
            {
                Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(lost), Is.True);
            }
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(TryRise(body), Is.True));
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsUp(body), Is.True);
            Assert.That(Speed(body), Is.EqualTo(0.4f * Run).Within(0.05f));

            var graph = SEntMan.System<SharedBodySystem>();
            var torso = graph.GetBodyChildrenOfType(body, BodyPartType.Torso).Single().Id;
            Assert.That(graph.AttachPart(torso, "left leg", leg), Is.True);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGOnSpareLegsComponent>(body), Is.False, "it has a leg, and still creeps on its back limbs");
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(body), Is.False);
        });
    }

    [Test]
    public async Task CyberneticLegsComeBackAfterAnEmp()
    {
        var body = await Tough();
        await Server.WaitAssertion(() =>
        {
            var graph = SEntMan.System<SharedBodySystem>();
            var torso = graph.GetBodyChildrenOfType(body, BodyPartType.Torso).Single().Id;
            foreach (var old in Legs(body))
            {
                Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(old), Is.True);
            }

            var here = SEntMan.GetComponent<TransformComponent>(body).Coordinates;
            Assert.That(graph.AttachPart(torso, "left leg", SEntMan.SpawnAttachedTo("SpeedLeftLeg", here)), Is.True);
            Assert.That(graph.AttachPart(torso, "right leg", SEntMan.SpawnAttachedTo("SpeedRightLeg", here)), Is.True);
        });
        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(body), Is.False, "Precondition: the new legs don't carry it.");
            SEntMan.System<SharedEmpSystem>().EmpPulse(SEntMan.GetComponent<TransformComponent>(body).Coordinates, 1f, 100f, TimeSpan.FromSeconds(14));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(TryRise(body), Is.True));
        await RunSeconds(6);
        await Server.WaitAssertion(() => Assert.That(IsUp(body), Is.True));
        await RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGOnSpareLegsComponent>(body), Is.False, "the pulse is over, and it still creeps on its back limbs");
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(body), Is.False);
            Assert.That(Speed(body), Is.GreaterThan(0.8f * Run), "still slow on its own legs");
        });
    }
}
