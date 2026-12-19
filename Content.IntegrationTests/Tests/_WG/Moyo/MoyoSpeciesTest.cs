#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Moyo;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Medical;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Components;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Light.Components;
using Content.Shared.Slippery;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo neither breathes nor slips, ignores pressure, bleeds deep-blue, has no lungs, liver or kidneys and carries a
/// sealed membrane, a macrochondria, a deep-blue sac and a vent with its purge; deep-blue poisons a human and not a Moyo.
/// </summary>
[TestFixture]
public sealed class MoyoSpeciesTest
{
    private const string DeepBlue = "WGDeepBlue";

    private static readonly string[] Spawnable =
    {
        "WGMobMoyoDummy",
        "WGClothingUniformAbyssSuit",
        "WGClothingHandsAbyssGloves",
        "WGClothingShoesAbyssThighhighs",
        "WGClothingOuterAbyssFormal",
        "WGClothingOuterArmorAbyssScout",
        "WGFoodMeatMoyo",
        "WGPartMoyoTorso",
        "WGDeepBluePack",
    };

    /// <summary>
    /// The character creator offers a Moyo no augment for the heart slot and drops one a saved Moyo has: the
    /// macrochondria sits there, and without it the membrane never seals (reported 2026-12-11). A human keeps them all.
    /// </summary>
    [Test]
    public async Task NoAugmentTakesTheMacrochondriaTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var hearts = WGAugmentRules.AugmentsFor("Human", WGAugmentSlot.Heart, proto, factory).ToList();
            Assert.That(hearts, Has.Count.GreaterThanOrEqualTo(5), "A human lost its heart augments.");
            Assert.That(WGAugmentRules.AugmentsFor("WGMoyo", WGAugmentSlot.Heart, proto, factory), Is.Empty, "A Moyo is offered a heart augment.");

            foreach (var heart in hearts)
            {
                var saved = new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Heart] = new WGAugmentChoice(heart.ID, null) };
                var none = new List<ProtoId<TraitPrototype>>();
                Assert.Multiple(() =>
                {
                    Assert.That(WGAugmentRules.Validate("WGMoyo", saved, none, proto, factory), Is.Empty, $"A saved Moyo keeps {heart.ID}.");
                    Assert.That(WGAugmentRules.Validate("Human", saved, none, proto, factory), Is.Not.Empty, $"A saved human lost {heart.ID}.");
                });
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MoyoBodySetupTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var body = entMan.System<SharedBodySystem>();

        EntityUid moyo = default;
        await server.WaitAssertion(() =>
        {
            moyo = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(moyo).Species.Id, Is.EqualTo("WGMoyo"));
                Assert.That(entMan.HasComponent<NoSlipComponent>(moyo), "A Moyo should not slip.");
                Assert.That(entMan.HasComponent<PressureImmunityComponent>(moyo), "A Moyo should ignore pressure.");
                Assert.That(entMan.HasComponent<RespiratorComponent>(moyo), Is.False, "A Moyo should not breathe.");
                Assert.That(entMan.HasComponent<UnpoweredFlashlightComponent>(moyo), "The antennae should be a toggleable light.");
                Assert.That(entMan.GetComponent<BloodstreamComponent>(moyo).BloodReagent.Id, Is.EqualTo(DeepBlue));
                Assert.That(body.GetBodyOrganEntityComps<LungComponent>(moyo), Is.Empty, "A Moyo should have no lungs.");
                Assert.That(body.GetBodyOrganEntityComps<LiverComponent>(moyo), Is.Empty, "A Moyo should have no liver.");
                Assert.That(body.GetBodyOrganEntityComps<WGKidneysComponent>(moyo), Is.Empty, "A Moyo should have no kidneys.");
                Assert.That(body.GetBodyOrgans(moyo).Count(), Is.EqualTo(5),
                    "A Moyo has a deep-core, eyes, a macrochondria, a deep-blue sac and a vent, and nothing else.");
                Assert.That(body.GetBodyOrganEntityComps<StomachComponent>(moyo).Select(sac => entMan.GetComponent<MetaDataComponent>(sac).EntityName),
                    Is.EqualTo(new[] { "Deep-Blue sac" }), "The stomach slot should hold the deep-blue sac, which eating and drinking look for.");
                Assert.That(body.GetBodyOrganEntityComps<WGMoyoMacrochondriaComponent>(moyo), Is.Not.Empty, "A Moyo should have a macrochondria.");
                Assert.That(body.GetBodyOrganEntityComps<WGMoyoVentComponent>(moyo), Is.Not.Empty, "A Moyo should have a vent.");
                Assert.That(entMan.HasComponent<WGMoyoPurgeComponent>(moyo), "The vent should grant the purge.");
                Assert.That(entMan.HasComponent<WGSealedMembraneComponent>(moyo), "A Moyo should have a sealed membrane.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The body is Moyo through and through: every part carries the Moyo wound profile under a Moyo name, a burn on it
    /// is a Moyo burn, and the analyzer lists it as one. Nothing a medic reads says slime.
    /// </summary>
    [Test]
    public async Task MoyoPartsAndWoundsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var body = entMan.System<SharedBodySystem>();
        var routing = entMan.System<WoundDamageRoutingSystem>();
        var wounds = entMan.System<WoundSystem>();
        var analyzer = entMan.System<HealthAnalyzerSystem>();

        EntityUid moyo = default;
        await server.WaitAssertion(() =>
        {
            moyo = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var parts = body.GetBodyChildren(moyo).ToList();
            Assert.That(parts, Has.Count.EqualTo(10), "A Moyo has a head, a torso and eight limbs.");
            Assert.Multiple(() =>
            {
                foreach (var (part, _) in parts)
                {
                    var name = entMan.GetComponent<MetaDataComponent>(part).EntityName;
                    Assert.That(name, Does.Contain("moyo").And.Not.Contain("slime"), $"{part} is named {name}.");
                    Assert.That(entMan.GetComponent<WoundableComponent>(part).Profile.Id,
                        Is.EqualTo("WGMoyoBodyPartProfile"), $"{name} carries the wrong wound profile.");
                }
            });

            var arm = parts.First(p => p.Component.PartType == BodyPartType.Arm && p.Component.Symmetry == BodyPartSymmetry.Left).Id;
            var heat = new DamageSpecifier { DamageDict = { ["Heat"] = FixedPoint2.New(30) } };
            Assert.That(routing.TryApplyPartDamage(moyo, arm, heat, null, ignoreResistances: true), "The arm took no heat.");
            Assert.That(wounds.GetWounds(arm).Select(w => w.Comp.Prototype.Id), Is.EqualTo(new[] { "WGMoyoBurnWound" }),
                "A burn on a Moyo should be a Moyo burn.");

            var listed = analyzer.BuildWoundDiagnostics(moyo);
            Assert.That(listed, Is.Not.Null, "The analyzer has no wound findings for a Moyo.");
            Assert.That(listed!.Parts.TryGetValue(TargetBodyPart.LeftArm, out var card), "The analyzer lists nothing on the burnt arm.");
            Assert.That(card.VisibleWounds.Select(w => w.Name.Id), Is.EqualTo(new[] { "wg-moyo-wound-burn" }),
                "The analyzer should list the burn under its Moyo name.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeepBluePoisonsHumansOnlyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var blood = entMan.System<BloodstreamSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitAssertion(() =>
        {
            moyo = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            foreach (var mob in new[] { moyo, human })
                Assert.That(blood.TryAddToChemicals(mob, new Solution(DeepBlue, 10)), Is.True);
        });
        await pair.RunSeconds(10);

        await server.WaitAssertion(() =>
        {
            var humanDamage = entMan.GetComponent<DamageableComponent>(human).Damage.DamageDict;
            var moyoDamage = entMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(humanDamage.GetValueOrDefault("Poison"), Is.GreaterThan(FixedPoint2.Zero),
                    $"Deep-blue did not poison the human: {Describe(humanDamage)}");
                Assert.That(moyoDamage.GetValueOrDefault("Poison"), Is.EqualTo(FixedPoint2.Zero),
                    $"Deep-blue poisoned the Moyo: {Describe(moyoDamage)}");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MoyoIgnoresVacuumTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid moyo = default;
        await server.WaitAssertion(() =>
        {
            moyo = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
        });
        await pair.RunSeconds(15);

        await server.WaitAssertion(() =>
        {
            var damage = entMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(damage.GetValueOrDefault("Asphyxiation"), Is.EqualTo(FixedPoint2.Zero),
                    $"A Moyo suffocated in vacuum: {Describe(damage)}");
                Assert.That(damage.GetValueOrDefault("Blunt"), Is.EqualTo(FixedPoint2.Zero),
                    $"A Moyo took pressure damage in vacuum: {Describe(damage)}");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static string Describe(Dictionary<string, FixedPoint2> damage)
    {
        return string.Join(", ", damage.Where(kv => kv.Value > FixedPoint2.Zero).Select(kv => $"{kv.Key}={kv.Value}"));
    }

    [Test]
    public async Task MoyoPrototypesSpawnTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var proto in Spawnable)
            {
                var uid = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Assert.That(entMan.EntityExists(uid), $"{proto} did not spawn.");
            }
        });
        await pair.RunTicksSync(5);

        await pair.CleanReturnAsync();
    }
}
