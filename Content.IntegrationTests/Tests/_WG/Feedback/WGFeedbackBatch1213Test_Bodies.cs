#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Wolfmed.Body;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.EntityEffects.Effects;
using Content.Server.Shuttles.Components;
using Content.Server.Temperature.Components;
using Content.Shared._Goobstation.MantisBlades;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Actions;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Drunk;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Rejuvenate;
using Content.Shared.StatusEffect;
using Content.Shared.Traits.Assorted;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Bug reports from the 2026-12-13 feedback export: bodies, medicine, implants and xenos.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1213BodiesTest : WolfmedGameTest
{
    private const string MantisAction = "ActionToggleRightMantisBlade";
    private static readonly ProtoId<DamageTypePrototype> Slash = "Slash";

    /// <summary>#2160: dexalin, dexalin plus, saline and iron poison a body on Avali blood whatever heart it has, and no other.</summary>
    [Test]
    public async Task AvaliMedicineFollowsTheBloodTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var avali = SEntMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var vox = SEntMan.SpawnAttachedTo("MobVox", map.GridCoords);
            var cyberHeart = SEntMan.SpawnAttachedTo("OrganHeartTSFShunt", map.GridCoords);
            var avaliHeart = SEntMan.System<SharedBodySystem>().GetBodyOrgans(avali)
                .Single(organ => organ.Component.SlotId == "heart").Id;

            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "Dexalin", "DexalinPlus", "Saline", "Iron" })
                {
                    var reagent = SProtoMan.Index<ReagentPrototype>(id);
                    // The strongest one: iron also poisons arachnids, a little.
                    var poison = reagent.Metabolisms!.Values.SelectMany(entry => entry.Effects).OfType<HealthChange>()
                        .OrderByDescending(effect => effect.Damage.DamageDict.GetValueOrDefault("Poison")).First();
                    Assert.That(poison.Damage.DamageDict.GetValueOrDefault("Poison"), Is.GreaterThan(FixedPoint2.Zero), $"{id} poisons nobody.");

                    bool Poisons(EntityUid body, EntityUid heart) => poison.ShouldApply(new EntityEffectReagentArgs(body,
                        SEntMan, heart, null, FixedPoint2.New(1), reagent, null, FixedPoint2.New(1)));

                    Assert.That(Poisons(avali, avaliHeart), Is.True, $"{id} spares an Avali.");
                    Assert.That(Poisons(avali, cyberHeart), Is.True, $"{id} spares an Avali with a cybernetic heart.");
                    Assert.That(Poisons(human, cyberHeart), Is.False, $"{id} poisons a human.");
                    Assert.That(Poisons(human, avaliHeart), Is.False, $"{id} poisons a human with an Avali heart.");
                    Assert.That(Poisons(vox, cyberHeart), Is.False, $"{id} poisons a Vox.");
                }
            });
        });
    }

    /// <summary>#2147: the cold's drunkenness never builds up, and a rejuvenated lizard is warm again.</summary>
    [Test]
    public async Task ColdLizardSobersUpTest()
    {
        var map = await CreateTestMap();
        EntityUid lizard = default;

        await Server.WaitAssertion(() =>
        {
            lizard = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords);
            // The trait makes drink count four times over, which is how the cold's share piled up.
            SEntMan.EnsureComponent<LightweightDrunkComponent>(lizard);
            SEntMan.GetComponent<TemperatureComponent>(lizard).CurrentTemperature = 280f;
        });
        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetTime(lizard, SharedDrunkSystem.DrunkKey, out var time),
                "A cold lizard isn't drunk at all.");
            Assert.That((time!.Value.Item2 - SGameTiming.CurTime).TotalSeconds, Is.LessThan(2.5), "The cold's drunkenness piled up.");

            SEntMan.EventBus.RaiseLocalEvent(lizard, new RejuvenateEvent());
            Assert.That(SEntMan.GetComponent<TemperatureComponent>(lizard).CurrentTemperature,
                Is.EqualTo(SEntMan.GetComponent<ThermalRegulatorComponent>(lizard).NormalBodyTemperature).Within(0.01f),
                "Rejuvenating left the lizard at room temperature.");
        });
        await RunSeconds(3);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(lizard, SharedDrunkSystem.DrunkKey), Is.False,
                "The rejuvenated lizard is still drunk."));
    }

    /// <summary>#2138: a xeno can't switch a thruster off. Nor can a person by hand: that is done at the helm.</summary>
    [Test]
    public async Task XenoLeavesThrustersAloneTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var thruster = SEntMan.SpawnAttachedTo("Thruster", map.GridCoords);
            var xeno = SEntMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var comp = SEntMan.GetComponent<ThrusterComponent>(thruster);
            Assert.That(comp.Enabled, "The thruster starts switched off.");

            SEntMan.EventBus.RaiseLocalEvent(thruster, new ActivateInWorldEvent(xeno, thruster, true));
            Assert.That(comp.Enabled, "A xeno switched the thruster off.");

            SEntMan.EventBus.RaiseLocalEvent(thruster, new ActivateInWorldEvent(human, thruster, true));
            Assert.That(comp.Enabled, "A click switched the thruster off.");
        });
    }

    /// <summary>#2135: an emergency medical pod holds the bleeding of whoever is inside, old wounds and new.</summary>
    [Test]
    public async Task MedicalPodHoldsBleedingTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var pod = SEntMan.SpawnAttachedTo("MedicalPod", map.GridCoords);
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var inside = containers.GetContainer(pod, "entity_storage");

            Cut(body, BodyPartSymmetry.Left);
            Assert.That(Bleed(body), Is.GreaterThan(0f), "The cut does not bleed.");

            Assert.That(containers.Insert(body, inside, force: true), "The patient didn't go in.");
            Assert.That(Bleed(body), Is.Zero, "The patient bleeds inside the pod.");

            Cut(body, BodyPartSymmetry.Right);
            Assert.That(Bleed(body), Is.Zero, "A wound opened inside the pod bleeds.");

            Assert.That(containers.Remove(body, inside), "The patient didn't come out.");
            Assert.That(SEntMan.HasComponent<WolfmedBleedHeldComponent>(body), Is.False);
            Assert.That(Bleed(body), Is.GreaterThan(0f), "The bleeding didn't come back outside the pod.");
        });
    }

    /// <summary>#2135: the pod holds internal bleeding too, which no bleed rate shows: only the blood level does.</summary>
    [Test]
    public async Task MedicalPodHoldsInternalBleedingTest()
    {
        var map = await CreateTestMap();
        EntityUid inside = default, outside = default;

        float Blood(EntityUid body) => SEntMan.System<BloodstreamSystem>().GetBloodLevelPercentage(body);

        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var wounds = SEntMan.System<WoundSystem>();
            var pod = SEntMan.SpawnAttachedTo("MedicalPod", map.GridCoords);
            inside = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            outside = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var body in new[] { inside, outside })
            {
                var torso = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Torso).Single().Id;
                // 2 u a second, well past the third of a unit a healthy body makes back.
                Assert.That(wounds.CreateOrMergeWound(torso, "InternalBleedingWound", FixedPoint2.New(200)), Is.Not.Null);
                Assert.That(Blood(body), Is.EqualTo(1f).Within(0.001f), "The patient starts short of blood.");
            }

            Assert.That(containers.Insert(inside, containers.GetContainer(pod, "entity_storage"), force: true), "The patient didn't go in.");
        });
        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Blood(outside), Is.LessThan(0.97f), "The internal bleed drains nothing.");
            Assert.That(Blood(inside), Is.EqualTo(1f).Within(0.001f), "The patient bleeds internally inside the pod.");
        });
    }

    /// <summary>#2115: a synth's tongue goes back into the slot it came out of.</summary>
    [Test]
    public async Task SynthTongueGoesBackInTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<SharedBodySystem>();
            var synth = SEntMan.SpawnAttachedTo("MobSynth", map.GridCoords);
            var head = bodies.GetBodyChildrenOfType(synth, BodyPartType.Head).Single().Id;
            var tongue = bodies.GetPartOrgans(head)
                .Single(organ => SEntMan.GetComponent<MetaDataComponent>(organ.Id).EntityPrototype?.ID == "OrganSynthTongue").Id;

            Assert.That(bodies.RemoveOrgan(tongue), "The tongue didn't come out.");
            var slot = SEntMan.GetComponent<OrganComponent>(tongue).SlotId;
            Assert.That(bodies.InsertOrgan(head, tongue, slot), $"The tongue didn't go back into slot '{slot}'.");
        });
    }

    /// <summary>#2115: a body is deaf without its ears and garbles without its tongue, until they are back; one that never had them is fine.</summary>
    [Test]
    public async Task EarsAndTongueMatterTest()
    {
        var map = await CreateTestMap();
        EntityUid synth = default, human = default, head = default, ears = default, tongue = default;

        bool Deaf(EntityUid body) => SEntMan.HasComponent<DeafComponent>(body);
        bool Tongueless(EntityUid body) => SEntMan.HasComponent<WolfmedMissingTongueComponent>(body);

        await Server.WaitAssertion(() =>
        {
            synth = SEntMan.SpawnAttachedTo("MobSynth", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var bodies = SEntMan.System<SharedBodySystem>();
            head = bodies.GetBodyChildrenOfType(synth, BodyPartType.Head).Single().Id;
            ears = bodies.GetPartOrgans(head).Single(organ => organ.Component.SlotId == WolfmedSenseOrganSystem.EarsSlot).Id;
            tongue = bodies.GetPartOrgans(head).Single(organ => organ.Component.SlotId == WolfmedSenseOrganSystem.TongueSlot).Id;
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            foreach (var body in new[] { synth, human })
            {
                Assert.That(Deaf(body), Is.False, $"{SEntMan.ToPrettyString(body)} spawned deaf.");
                Assert.That(Tongueless(body), Is.False, $"{SEntMan.ToPrettyString(body)} spawned without speech.");
            }

            var bodies = SEntMan.System<SharedBodySystem>();
            Assert.That(bodies.RemoveOrgan(ears));
            Assert.That(bodies.RemoveOrgan(tongue));
        });
        // Long enough for the upkeep that puts the deafness back after a knockout.
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Deaf(synth), "A synth without its audio pack still hears.");
            Assert.That(Tongueless(synth), "A synth without its tongue still speaks clearly.");
            Assert.That(WolfmedSenseOrganSystem.Garble("Hello there"), Is.EqualTo("Hehho hhehe"));

            var bodies = SEntMan.System<SharedBodySystem>();
            Assert.That(bodies.InsertOrgan(head, ears, WolfmedSenseOrganSystem.EarsSlot));
            Assert.That(bodies.InsertOrgan(head, tongue, WolfmedSenseOrganSystem.TongueSlot));
        });
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Deaf(synth), Is.False, "The audio pack didn't bring the synth's hearing back.");
            Assert.That(Tongueless(synth), Is.False, "The tongue didn't bring the synth's speech back.");
        });
    }

    /// <summary>#2109: a revolver counts the rounds it can still fire, not the casings left in the cylinder.</summary>
    [Test]
    public async Task RevolverCountsLiveRoundsTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var gun = SEntMan.SpawnAttachedTo("WeaponRevolverInspector", map.GridCoords);

            int Rounds()
            {
                var count = new GetAmmoCountEvent();
                SEntMan.EventBus.RaiseLocalEvent(gun, ref count);
                return count.Count;
            }

            var loaded = Rounds();
            Assert.That(loaded, Is.GreaterThan(1));
            var fired = new List<(EntityUid? Entity, IShootable Shootable)>();
            SEntMan.EventBus.RaiseLocalEvent(gun, new TakeAmmoEvent(1, fired, map.GridCoords, null, true));
            Assert.That(Rounds(), Is.EqualTo(loaded - 1), "The spent casing still counts as a round.");

            // Gone in the same tick: a connected client errors on a round that was made and fired in one.
            foreach (var (bullet, _) in fired)
            {
                SEntMan.DeleteEntity(bullet);
            }

            SEntMan.DeleteEntity(gun);
        });
    }

    /// <summary>#2082: the mantis blade's action leaves with its arm and comes back with it, once.</summary>
    [Test]
    public async Task MantisBladeComesBackWithItsArmTest()
    {
        var map = await CreateTestMap();
        EntityUid mob = default, arm = default, torso = default;
        var slot = string.Empty;

        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            arm = Arm(mob, BodyPartSymmetry.Right);
            var mantis = SEntMan.ComponentFactory.GetComponent<MantisBladeArmComponent>();
            mantis.ActionProto = MantisAction;
            SEntMan.AddComponent(arm, mantis);
            Assert.That(MantisActions(mob), Is.EqualTo(1), "The arm gave no action.");

            (torso, slot) = SEntMan.System<SharedBodySystem>().GetParentPartAndSlotOrNull(arm)!.Value;
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(arm), "The arm didn't come off.");
        });
        await RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(MantisActions(mob), Is.Zero, "The action outlived the arm.");
            Assert.That(SEntMan.System<SharedBodySystem>().AttachPart(torso, slot, arm), "The arm didn't go back on.");
            Assert.That(MantisActions(mob), Is.EqualTo(1), "The reattached arm didn't give its action back.");
        });
    }

    private EntityUid Arm(EntityUid body, BodyPartSymmetry side) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: side).Single().Id;

    private void Cut(EntityUid body, BodyPartSymmetry side)
    {
        Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, Arm(body, side),
            new DamageSpecifier(SProtoMan.Index(Slash), 15), ignoreResistances: true), Is.True);
    }

    private float Bleed(EntityUid body) => SEntMan.GetComponent<BloodstreamComponent>(body).BleedAmount;

    private int MantisActions(EntityUid mob) => SEntMan.System<SharedActionsSystem>().GetActions(mob)
        .Count(action => SEntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == MantisAction);
}
