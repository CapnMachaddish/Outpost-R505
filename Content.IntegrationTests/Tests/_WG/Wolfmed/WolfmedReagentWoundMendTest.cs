#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Wolfmed.Medical;
using Content.Server.EntityEffects.Effects;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// "Healing chems don't heal wounds": removed damage only took 0.15 off a wound and stopped once the part's damage was
/// gone. A healing reagent now closes wolfmed.reagent_wound_mend severity per unit healed, worst wound first, and
/// takes the stored damage the closed wounds no longer stand for off the part, so the doll and the wounds tab agree.
/// </summary>
[TestFixture]
[TestOf(typeof(WolfmedReagentWoundMendSystem))]
public sealed class WolfmedReagentWoundMendTest : WolfmedGameTest
{
    /// <summary>Bicaridine closes a cut whose part shows no damage left, at its brute heal per tick.</summary>
    [Test]
    public async Task BicaridineClosesAWoundWithNoDamageLeftTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = Part(body, BodyPartType.Torso, BodyPartSymmetry.None);
            var bicaridine = Effect<EvenHealthChange>("Bicaridine");
            var perTick = -bicaridine.Damage["Brute"] * Server.CfgMan.GetCVar(WolfmedCVars.ReagentWoundMend);

            var cut = wounds.CreateOrMergeWound(torso, "SlashWound", 10)!.Value;
            bicaridine.Effect(Args(body));
            Assert.That(SEntMan.GetComponent<WoundComponent>(cut).Severity,
                Is.EqualTo(FixedPoint2.New(10) - perTick), "one tick closes its heal off the wound.");

            for (var tick = 0; tick < 20 && IsOpen(torso, cut); tick++)
                bicaridine.Effect(Args(body));
            Assert.That(IsOpen(torso, cut), Is.False, "the cut closes.");
        });
    }

    /// <summary>The worst wound of the healed types closes first; a burn is left to burn medicine.</summary>
    [Test]
    public async Task WorstMatchingWoundFirstTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = Part(body, BodyPartType.Torso, BodyPartSymmetry.None);
            var leg = Part(body, BodyPartType.Leg, BodyPartSymmetry.Left);
            var mend = SEntMan.System<WolfmedReagentWoundMendSystem>();

            var bruise = wounds.CreateOrMergeWound(leg, "BluntWound", 10)!.Value;
            var cut = wounds.CreateOrMergeWound(torso, "SlashWound", 30)!.Value;
            var burn = wounds.CreateOrMergeWound(torso, "BurnWound", 30)!.Value;

            mend.Mend(body, new[] { "Blunt", "Slash", "Piercing" }, FixedPoint2.New(5),
                new HashSet<TreatmentCapability> { TreatmentCapability.Biological });

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<WoundComponent>(cut).Severity, Is.EqualTo(FixedPoint2.New(25)));
                Assert.That(SEntMan.GetComponent<WoundComponent>(bruise).Severity, Is.EqualTo(FixedPoint2.New(10)));
                Assert.That(SEntMan.GetComponent<WoundComponent>(burn).Severity, Is.EqualTo(FixedPoint2.New(30)));
            });
        });
    }

    /// <summary>Bleeds and mechanical-only healing are not a brute chem's to close.</summary>
    [Test]
    public async Task LeavesBleedsAndOtherMaterialsTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = Part(body, BodyPartType.Torso, BodyPartSymmetry.None);
            var mend = SEntMan.System<WolfmedReagentWoundMendSystem>();

            var bleed = wounds.CreateOrMergeWound(torso, "SystemicBleedingWound", 10)!.Value;
            var cut = wounds.CreateOrMergeWound(torso, "SlashWound", 10)!.Value;

            mend.Mend(body, new[] { "Slash" }, FixedPoint2.New(5),
                new HashSet<TreatmentCapability> { TreatmentCapability.Mechanical });
            Assert.That(SEntMan.GetComponent<WoundComponent>(cut).Severity, Is.EqualTo(FixedPoint2.New(10)),
                "a mechanical-only heal leaves organic flesh alone.");

            mend.Mend(body, new[] { "Blunt", "Slash", "Piercing", "Bloodloss" }, FixedPoint2.New(50),
                new HashSet<TreatmentCapability> { TreatmentCapability.Biological });
            Assert.Multiple(() =>
            {
                Assert.That(IsOpen(torso, cut), Is.False);
                Assert.That(SEntMan.GetComponent<WoundComponent>(bleed).Severity, Is.EqualTo(FixedPoint2.New(10)),
                    "a bleed closes only under gauze, sutures or surgery.");
            });
        });
    }

    /// <summary>
    /// What the mend closes comes off the part too: the doll, the body total and the wounds tab agree. A mend of other
    /// types leaves both the wound and its damage alone.
    /// </summary>
    [Test]
    public async Task MendTakesTheDamageWithItTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var routing = SEntMan.System<WoundDamageRoutingSystem>();
            var mend = SEntMan.System<WolfmedReagentWoundMendSystem>();
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = Part(body, BodyPartType.Torso, BodyPartSymmetry.None);
            var biological = new HashSet<TreatmentCapability> { TreatmentCapability.Biological };
            var factor = Server.CfgMan.GetCVar(WolfmedCVars.ReagentWoundMend);

            Assert.That(routing.TryApplyPartDamage(body, torso, WolfmedScenario.Spec("Heat", 10), null, ignoreResistances: true),
                "the torso took no heat.");
            var burn = wounds.GetWounds(torso).Single(wound => wound.Comp.Prototype == "BurnWound");
            Assert.That(burn.Comp.Severity, Is.EqualTo(FixedPoint2.New(10)), "BurnWound's Heat severity multiplier is 1.");

            mend.Mend(body, new[] { "Slash" }, FixedPoint2.New(10), biological);
            Assert.Multiple(() =>
            {
                Assert.That(burn.Comp.Severity, Is.EqualTo(FixedPoint2.New(10)), "a brute mend leaves a burn alone,");
                Assert.That(Stored(torso, "Heat"), Is.EqualTo(FixedPoint2.New(10)), "and its damage with it.");
            });

            var closed = FixedPoint2.New(4) * factor;
            mend.Mend(body, new[] { "Heat" }, FixedPoint2.New(4), biological);
            Assert.Multiple(() =>
            {
                Assert.That(burn.Comp.Severity, Is.EqualTo(FixedPoint2.New(10) - closed));
                Assert.That(Stored(torso, "Heat"), Is.EqualTo(FixedPoint2.New(10) - closed),
                    "the mend takes the damage it closed off the part,");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(body).TotalDamage, Is.EqualTo(FixedPoint2.New(10) - closed),
                    "and the body total follows.");
            });

            mend.Mend(body, new[] { "Heat" }, FixedPoint2.New(20), biological);
            Assert.Multiple(() =>
            {
                Assert.That(IsOpen(torso, burn), Is.False, "the burn closes.");
                Assert.That(Stored(torso, "Heat"), Is.EqualTo(FixedPoint2.Zero), "no wound, no damage.");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(body).TotalDamage, Is.EqualTo(FixedPoint2.Zero));
            });
        });
    }

    /// <summary>
    /// A heat trickle under the Platelet Factories mend: the trait closed 0.30 severity a second but healed about 0.03
    /// stored Heat, so the doll climbed (4.19 over a minute) while the wounds tab stayed empty. Both stay at zero now.
    /// </summary>
    [Test]
    public async Task PlateletTrickleKeepsDollAndWoundsTogetherTest()
    {
        var map = await CreateTestMap();
        var damageable = Server.System<DamageableSystem>();
        EntityUid body = default;

        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var platelets = SEntMan.EnsureComponent<PlateletFactoriesComponent>(body);
            platelets.DamagePerInterval =
                new DamageSpecifier(SProtoMan.Index<DamageGroupPrototype>("Brute"), FixedPoint2.New(-0.15f)) +
                new DamageSpecifier(SProtoMan.Index<DamageGroupPrototype>("Burn"), FixedPoint2.New(-0.15f));
        });
        await Pair.RunTicksSync(5);

        for (var second = 0; second < 30; second++)
        {
            await Server.WaitPost(() => damageable.TryChangeDamage(body, WolfmedScenario.Spec("Heat", 0.1f),
                ignoreResistances: true, interruptsDoAfters: false));
            await RunSeconds(1);
        }

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var stored = FixedPoint2.Zero;
            Assert.Multiple(() =>
            {
                foreach (var (part, _) in SEntMan.System<SharedBodySystem>().GetBodyChildren(body))
                {
                    var heat = Stored(part, "Heat");
                    var severity = wounds.GetWounds(part).Aggregate(FixedPoint2.Zero, (sum, wound) => sum + wound.Comp.Severity);
                    stored += heat;
                    Assert.That(heat.Float(), Is.EqualTo(severity.Float()).Within(0.011),
                        $"{part}: {heat} stored Heat against {severity} of wound severity.");
                }

                Assert.That(stored, Is.LessThanOrEqualTo(FixedPoint2.New(0.11)), "the trickle piles up on the doll.");
                Assert.That(SEntMan.GetComponent<DamageableComponent>(body).TotalDamage, Is.LessThanOrEqualTo(FixedPoint2.New(0.11)));
            });
        });
    }

    private FixedPoint2 Stored(EntityUid part, string type) =>
        SEntMan.GetComponent<DamageableComponent>(part).Damage.DamageDict.GetValueOrDefault(type);

    private T Effect<T>(string reagent) where T : EntityEffect =>
        SProtoMan.Index<ReagentPrototype>(reagent).Metabolisms!["Medicine"].Effects.OfType<T>().First();

    private bool IsOpen(EntityUid part, EntityUid wound) =>
        SEntMan.System<WoundSystem>().GetWounds(part).Any(open => open.Owner == wound);

    private EntityEffectReagentArgs Args(EntityUid body) =>
        new(body, SEntMan, null, null, FixedPoint2.New(1), null, null, FixedPoint2.New(1));

    private EntityUid Part(EntityUid body, BodyPartType type, BodyPartSymmetry symmetry) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildren(body)
            .Single(part => part.Component.PartType == type && part.Component.Symmetry == symmetry).Id;
}
