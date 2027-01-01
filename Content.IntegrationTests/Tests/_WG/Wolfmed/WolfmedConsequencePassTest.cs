using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Wolfmed.Body;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server._Goobstation.Sandevistan;
using Content.Shared._Goobstation.Sandevistan;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// The consequence pass: a battered part lets more through to its organs, a hand or foot can be switched off, a
/// broken arm drops things, a chassis's arcs don't stack their lockup, EMPs feed back through cyberware, a Downed body
/// has to struggle out of a grab, and a Sandevistan costs blood.
/// </summary>
[TestFixture]
public sealed class WolfmedConsequencePassTest : WolfmedGameTest
{
    [Test]
    public async Task WornPartLowersReachLinesTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        await OverrideCVar(Side.Server, WolfmedCVars.OrganReachWear, 0.6f);
        await OverrideCVar(Side.Server, WolfmedCVars.OrganReachWearStart, 0.5f);

        await server.WaitAssertion(() =>
        {
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = entities.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Torso).Single().Id;
            var data = entities.GetComponent<WolfmedBodyPartComponent>(torso);
            var threshold = entities.System<WolfmedOrganThresholdSystem>();

            Assert.That(threshold.GetWearScale(torso, data), Is.EqualTo(1f).Within(0.001f), "a fresh torso is worn.");

            // Three quarters of the max: halfway from the start of the wear to a full part.
            entities.System<Content.Shared._WG.Wolfmed.Compat.WolfmedDamageableSystem>()
                .SetDamage(torso, WolfmedScenario.Spec("Blunt", data.MaxDamage.Float() * 0.75f));
            Assert.That(threshold.GetWearScale(torso, data), Is.EqualTo(0.7f).Within(0.01f));
        });
    }

    [Test]
    public async Task HandSwitchesOffBelowShitmedLineTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var hand = entities.System<SharedBodySystem>()
                .GetBodyChildrenOfType(body, BodyPartType.Hand, symmetry: BodyPartSymmetry.Left).Single();
            var max = entities.GetComponent<WolfmedBodyPartComponent>(hand.Id).MaxDamage.Float();
            Assert.That(max * WolfmedLimbIntegrity.DisableFraction, Is.LessThan(90f), "a hand can reach Shitmed's line.");

            entities.System<Content.Shared._WG.Wolfmed.Compat.WolfmedDamageableSystem>()
                .SetDamage(hand.Id, WolfmedScenario.Spec("Blunt", max * WolfmedLimbIntegrity.DisableFraction + 1f));
            entities.System<SharedBodySystem>().CheckBodyPart(hand, null, false);
            Assert.That(hand.Component.Enabled, Is.False, "a hand past its share of max damage still works.");
        });
    }

    [Test]
    public async Task ShortCircuitArcsDoNotStackTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var arc = new WolfmedShortCircuitBehavior { Stun = TimeSpan.FromSeconds(2.2) };
            for (var i = 0; i < 10; i++)
            {
                entities.System<WolfmedShortCircuitSystem>().Arc(body, arc);
            }

            Assert.That(entities.System<StatusEffectsSystem>().TryGetTime(body, "Stun", out var time), Is.True);
            Assert.That((time!.Value.Item2 - timing.CurTime).TotalSeconds, Is.LessThanOrEqualTo(2.3),
                "ten arcs in one tick stacked their lockup.");
        });
    }

    [Test]
    public async Task BrokenArmDropsWhatItHoldsTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        await OverrideCVar(Side.Server, WolfmedCVars.FractureDropChance, 1f);

        EntityUid body = default, item = default;
        await server.WaitAssertion(() =>
        {
            body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            item = entities.SpawnAttachedTo("Crowbar", map.GridCoords);
            var hands = entities.System<SharedHandsSystem>();
            var handsComp = entities.GetComponent<HandsComponent>(body);
            var left = hands.EnumerateHands(body, handsComp).Single(hand => hand.Location == HandLocation.Left);
            Assert.That(hands.TryPickup(body, item, left, checkActionBlocker: false, animate: false, handsComp: handsComp));

            var arm = entities.System<SharedBodySystem>()
                .GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            var wounds = entities.System<WoundSystem>();
            // The fracture component and its grade come from the damage path, which rolls; set them by hand.
            var wound = wounds.CreateOrMergeWound(arm, "BoneFractureWound", FixedPoint2.New(40));
            Assert.That(wound, Is.Not.Null);
            entities.EnsureComponent<WoundFractureComponent>(wound!.Value).Grade = FractureGrade.Displaced;
            Assert.That(entities.System<WoundFractureSystem>().GetFracture(arm), Is.Not.Null);
        });

        await RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<SharedHandsSystem>().IsHolding(body, item), Is.False,
                "an unsplinted broken arm held on.");
        });
    }

    [Test]
    public async Task EmpFeedsBackThroughCyberwareTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();
        await OverrideCVar(Side.Server, WolfmedCVars.EmpCyberOrganDamage, 5f);
        await OverrideCVar(Side.Server, WolfmedCVars.EmpCyberPain, 10f);

        EntityUid heart = default, head = default;
        FixedPoint2 before = default;
        await server.WaitAssertion(() =>
        {
            var graph = entities.System<SharedBodySystem>();
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            heart = graph.GetBodyOrgans(body).Single(organ => entities.HasComponent<HeartComponent>(organ.Id)).Id;
            entities.EnsureComponent<CyberneticsComponent>(heart);
            head = graph.GetBodyChildrenOfType(body, BodyPartType.Head).Single().Id;
            before = entities.GetComponent<WolfmedOrganComponent>(heart).Health;

            entities.System<SharedEmpSystem>().EmpPulse(map.GridCoords, 3f, 10000f, TimeSpan.FromSeconds(5));
        });

        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WolfmedOrganComponent>(heart).Health.Float(),
                    Is.EqualTo(before.Float() - 5f).Within(0.01f), "the cybernetic heart took no feedback.");
                Assert.That(entities.System<PainSystem>().GetRawPain(head), Is.GreaterThan(FixedPoint2.Zero),
                    "the head felt nothing.");
            });
        });
    }

    [Test]
    public async Task DownedBodyStrugglesOutOfAGrabTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var puller = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var pulling = entities.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(puller, victim), Is.True);
            entities.EnsureComponent<WolfmedDownedComponent>(victim);

            var resist = new StopBeingPulledAlertEvent();
            entities.EventBus.RaiseLocalEvent(victim, (object) resist, true);
            Assert.Multiple(() =>
            {
                Assert.That(resist.Handled, Is.True);
                Assert.That(entities.GetComponent<PullableComponent>(victim).Puller, Is.EqualTo(puller),
                    "resisting while Downed let go at once.");
                Assert.That(entities.TryGetComponent(victim, out DoAfterComponent doAfter) && doAfter.DoAfters.Count > 0,
                    Is.True, "resisting while Downed started no struggle.");
            });
        });
    }

    [Test]
    public async Task SandevistanCostsBloodTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.EnsureComponent<SandevistanUserComponent>(body);
            var blood = entities.System<BloodstreamSystem>();
            var before = blood.GetBloodLevelPercentage(body);

            entities.EventBus.RaiseLocalEvent(body, new ToggleSandevistanEvent { Performer = body });

            Assert.That(blood.GetBloodLevelPercentage(body), Is.EqualTo(before - 0.15f).Within(0.01f));
            Assert.That(entities.GetComponent<SandevistanUserComponent>(body).Active, Is.Not.Null);
        });
    }
}
