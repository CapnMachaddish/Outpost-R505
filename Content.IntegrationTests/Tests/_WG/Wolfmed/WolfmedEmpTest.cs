using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.Wolfmed.Emp;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// An EMP burns machine body parts and leaves flesh alone: a whole chassis shares the per-body budget, a lone
/// cybernetic limb takes the per-part figure, and an organic body takes nothing. A burst of pulses counts as one.
/// </summary>
[TestFixture]
[TestOf(typeof(WolfmedEmpSystem))]
public sealed class WolfmedEmpTest : WolfmedGameTest
{
    [Test]
    public async Task EmpBurnsMachinePartsOnlyTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var entities = server.ResolveDependency<IEntityManager>();
        var map = await CreateTestMap();

        EntityUid ipc = default, cyborg = default, human = default, leg = default;
        await server.WaitAssertion(() =>
        {
            var graph = entities.System<SharedBodySystem>();
            ipc = entities.SpawnAttachedTo("MobIPC", map.GridCoords);
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            cyborg = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            var torso = graph.GetBodyChildrenOfType(cyborg, BodyPartType.Torso).Single().Id;
            var old = graph.GetBodyChildrenOfType(cyborg, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.That(entities.System<WolfmedBodySystem>().TryDetachPart(old), Is.True);
            leg = entities.SpawnAttachedTo("SpeedLeftLeg", map.GridCoords);
            Assert.That(graph.AttachPart(torso, "left leg", leg), Is.True);

            entities.System<SharedEmpSystem>().EmpPulse(map.GridCoords, 3f, 10000f, System.TimeSpan.FromSeconds(5));
        });

        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var config = server.CfgMan;
            var perPart = FixedPoint2.New(config.GetCVar(WolfmedCVars.EmpPartDamage));
            var perBody = FixedPoint2.New(config.GetCVar(WolfmedCVars.EmpBodyDamage));

            Assert.Multiple(() =>
            {
                Assert.That(Shock(entities, human), Is.EqualTo(FixedPoint2.Zero), "flesh is not a circuit.");
                Assert.That(Shock(entities, leg), Is.EqualTo(perPart), "one cybernetic limb takes the whole per-part hit.");
                Assert.That(Total(entities, ipc), Is.GreaterThan(FixedPoint2.Zero), "a chassis is all machine.");
                Assert.That(Total(entities, ipc), Is.LessThanOrEqualTo(perBody + 1), "and shares one budget per pulse.");

                // Burnt-out machine parts spark until someone fixes them; flesh never does.
                Assert.That(entities.HasComponent<Content.Server._WG.Wolfmed.Gore.WolfmedMachineSparkComponent>(ipc), Is.True);
                Assert.That(entities.HasComponent<Content.Server._WG.Wolfmed.Gore.WolfmedMachineSparkComponent>(cyborg), Is.True);
                Assert.That(entities.HasComponent<Content.Server._WG.Wolfmed.Gore.WolfmedMachineSparkComponent>(human), Is.False);
            });
        });
    }

    /// <summary>
    /// Feedback #2173: a burst of EMP rounds destroyed cybernetic eyes in half a second. Pulses inside
    /// wolfmed.emp_body_interval hurt a body once, its organs and its parts alike; the next one after it hurts again.
    /// </summary>
    [Test]
    public async Task EmpBurstCountsOnceTest()
    {
        await OverrideCVar(Side.Server, WolfmedCVars.EmpPartDamage, 5f);
        await OverrideCVar(Side.Server, WolfmedCVars.EmpBodyInterval, 5f);
        var map = await CreateTestMap();
        EntityUid leg = default, heart = default;

        await Server.WaitAssertion(() =>
        {
            var graph = SEntMan.System<SharedBodySystem>();
            var cyborg = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = graph.GetBodyChildrenOfType(cyborg, BodyPartType.Torso).Single().Id;
            var old = graph.GetBodyChildrenOfType(cyborg, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(old), Is.True);
            leg = SEntMan.SpawnAttachedTo("SpeedLeftLeg", map.GridCoords);
            Assert.That(graph.AttachPart(torso, "left leg", leg), Is.True);

            var flesh = graph.GetBodyOrgans(cyborg).Single(organ => organ.Component.SlotId == "heart").Id;
            Assert.That(graph.RemoveOrgan(flesh), Is.True);
            heart = SEntMan.SpawnAttachedTo("OrganHeartTSFShunt", map.GridCoords);
            Assert.That(graph.InsertOrgan(torso, heart, "heart"), Is.True);
        });

        FixedPoint2 Heart() => SEntMan.GetComponent<WolfmedOrganComponent>(heart).Health;
        async Task Pulse()
        {
            await Server.WaitPost(() =>
                SEntMan.System<SharedEmpSystem>().EmpPulse(map.GridCoords, 3f, 10f, System.TimeSpan.FromSeconds(1)));
            await RunTicksSync(5);
        }

        var whole = FixedPoint2.Zero;
        await Server.WaitPost(() => whole = Heart());
        await Pulse();
        FixedPoint2 hurt = default, burnt = default;
        await Server.WaitAssertion(() =>
        {
            hurt = Heart();
            burnt = Shock(SEntMan, leg);
            Assert.That(hurt, Is.LessThan(whole), "the first pulse left the cybernetic heart alone.");
            Assert.That(burnt, Is.GreaterThan(FixedPoint2.Zero), "the first pulse left the cybernetic leg alone.");
        });

        for (var i = 0; i < 3; i++)
        {
            await Pulse();
        }

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Heart(), Is.GreaterThanOrEqualTo(hurt), "the rest of the burst hurt the heart again.");
            Assert.That(Shock(SEntMan, leg), Is.LessThanOrEqualTo(burnt), "the rest of the burst burnt the leg again.");
        }));

        await RunSeconds(5);
        var rested = FixedPoint2.Zero;
        await Server.WaitPost(() => rested = Heart());
        await Pulse();
        await Server.WaitAssertion(() => Assert.That(Heart(), Is.LessThan(rested), "a pulse after the interval did nothing."));
    }

    /// <summary>Two cybernetic legs give out in a pulse and carry the body again when it ends, with nobody touching them.</summary>
    [Test]
    public async Task LegsWorkAgainAfterAnEmpTest()
    {
        var map = await CreateTestMap();
        EntityUid cyborg = default;
        await Server.WaitPost(() =>
        {
            cyborg = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            // The test map has no air.
            SEntMan.RemoveComponent<BarotraumaComponent>(cyborg);
            SEntMan.RemoveComponent<RespiratorComponent>(cyborg);
            var legs = new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [WGAugmentSlot.LeftLeg] = new("WGAugmentCyberLeftLeg", null),
                [WGAugmentSlot.RightLeg] = new("WGAugmentCyberRightLeg", null),
            };
            SEntMan.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(cyborg, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithAugments(legs));
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Legs(cyborg).All(leg => SEntMan.HasComponent<CyberneticsComponent>(leg)), Is.True, "Precondition: flesh legs.");
            Assert.That(SEntMan.HasComponent<WolfmedDownedComponent>(cyborg), Is.False, "Precondition: it is down already.");
            SEntMan.System<SharedEmpSystem>().EmpPulse(map.GridCoords, 1f, 100f, System.TimeSpan.FromSeconds(2));
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<WolfmedDownedComponent>(cyborg), Is.True, "dead legs carried it."));
        await RunSeconds(4);

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var leg in Legs(cyborg))
            {
                Assert.That(SEntMan.GetComponent<CyberneticsComponent>(leg).Disabled, Is.False, "the pulse never ended.");
                Assert.That(SEntMan.GetComponent<BodyPartFunctionalityComponent>(leg).State,
                    Is.Not.EqualTo(BodyPartFunctionalityState.Disabled), "a leg still counts as lost.");
            }

            Assert.That(SEntMan.GetComponent<WolfmedConsciousnessComponent>(cyborg).Cause, Is.Not.EqualTo(WolfmedCause.Legs));
        }));
    }

    private EntityUid[] Legs(EntityUid body) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Leg).Select(leg => leg.Id).ToArray();

    private static FixedPoint2 Shock(IEntityManager entities, EntityUid uid) =>
        entities.GetComponent<DamageableComponent>(uid).Damage.DamageDict
            .GetValueOrDefault(new ProtoId<DamageTypePrototype>("Shock"));

    private static FixedPoint2 Total(IEntityManager entities, EntityUid body) =>
        entities.System<SharedBodySystem>().GetBodyChildren(body)
            .Aggregate(FixedPoint2.Zero, (sum, part) => sum + Shock(entities, part.Id));
}
