#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Systems;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Lathe;
using Content.Shared.Mobs.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// What the medical biofabricator grows for a Moyo, asked for by a medic on 2026-12-02: no Moyo organ grows back and
/// neither does the head, a bio-synthetic heart is no macrochondria, and nothing stood in for a vent. Every organ but
/// the deep-core has a recipe, the grown macrochondria holds no plasma for the grinder, the grown organs take in a
/// Moyo, and a hollow Moyo head sewn on wears the antennae and markings the lost head did.
/// </summary>
[TestFixture]
public sealed class MoyoFabricatorTest : WolfmedGameTest
{
    private const string Fabricator = "MedicalBiofabricator";
    private const string HollowHead = "WGPartMoyoHeadHollow";
    private const string GrownHeart = "WGOrganMoyoMacrochondriaGrown";
    private const string Antennae = "WGMoyoAntennae";
    private const string Cheeks = "WGMoyoCheekDotsHead";

    [Test]
    public async Task EveryOrganButTheDeepCoreIsGrownTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var prototypes = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var solutions = server.System<SharedSolutionContainerSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(prototypes.Index<EntityPrototype>(Fabricator).TryComp(out LatheComponent? lathe, factory),
                "The biofabricator is no lathe.");
            var results = lathe!.StaticPacks
                .SelectMany(pack => prototypes.Index(pack).Recipes)
                .Select(recipe => prototypes.Index(recipe).Result)
                .Where(result => result != null)
                .Select(result => result!.Value.Id)
                .ToHashSet();

            foreach (var (slot, organ) in prototypes.Index<BodyPrototype>("WGMoyo").Slots.Values.SelectMany(part => part.Organs))
            {
                var grown = results.Any(result => result == organ || Parents(prototypes, result).Contains(organ));
                if (slot == "brain")
                    Assert.That(grown, Is.False, "The biofabricator grows a deep-core: that is the patient, not a spare.");
                else
                    Assert.That(grown, $"The biofabricator grows nothing for a Moyo's {slot} slot ({organ}).");
            }

            Assert.That(results, Does.Contain(HollowHead), "The biofabricator grows no hollow Moyo head.");
            foreach (var id in results.Where(result => result.StartsWith("WGOrganMoyo") || result.StartsWith("WGPartMoyo")))
            {
                var piece = SEntMan.SpawnAttachedTo(id, map.GridCoords);
                Assert.That(SEntMan.HasComponent<WGMoyoTissueComponent>(piece), $"{id} is not Moyo tissue: another species could take it.");
                SEntMan.DeleteEntity(piece);
            }

            // The grown macrochondria is the macrochondria in everything but the plasma it has yet to burn.
            var natural = SEntMan.SpawnAttachedTo("WGOrganMoyoMacrochondria", map.GridCoords);
            var grownHeart = SEntMan.SpawnAttachedTo(GrownHeart, map.GridCoords);
            Assert.Multiple(() =>
            {
                Assert.That(Fuel(natural), Is.GreaterThan(0f), "The macrochondria holds no plasma, so the test compares nothing.");
                Assert.That(Fuel(grownHeart), Is.Zero, "A grown macrochondria turns biomass into plasma in the grinder.");
                Assert.That(SEntMan.HasComponent<WGMoyoMacrochondriaComponent>(grownHeart), "A grown macrochondria is no macrochondria.");
                Assert.That(Name(grownHeart), Is.EqualTo(Name(natural)), "A grown macrochondria goes by another name.");
            });

            // The hollow head says what it is, and is a Moyo head in every other way.
            var hollow = SEntMan.SpawnAttachedTo(HollowHead, map.GridCoords);
            var plain = SEntMan.SpawnAttachedTo("WGPartMoyoHead", map.GridCoords);
            Assert.Multiple(() =>
            {
                Assert.That(Name(hollow), Is.Not.Empty.And.Not.EqualTo(Name(plain)), "The hollow head does not say it is hollow.");
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(hollow).EntityDescription, Is.Not.Empty, "The hollow head has no description.");
                Assert.That(SEntMan.GetComponent<BodyPartComponent>(hollow).PartType, Is.EqualTo(BodyPartType.Head));
            });
        });

        float Fuel(EntityUid organ) => solutions.TryGetSolution(organ, "fuel", out _, out var fuel) ? fuel.Volume.Float() : -1f;
        string Name(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityName;
    }

    /// <summary>Every prototype an entity prototype inherits from, nearest first.</summary>
    private static IEnumerable<string> Parents(IPrototypeManager prototypes, string id)
    {
        if (!prototypes.TryIndex<EntityPrototype>(id, out var prototype) || prototype.Parents == null)
            yield break;

        foreach (var parent in prototype.Parents)
        {
            yield return parent;
            foreach (var above in Parents(prototypes, parent))
                yield return above;
        }
    }

    /// <summary>
    /// A vent and a macrochondria from the biofabricator in place of the ones a Moyo lost: the vent brings the purge
    /// back, and neither is rejected, as a bio-synthetic heart would not be but with the organ's own work done.
    /// </summary>
    [Test]
    public async Task GrownOrgansTakeInAMoyoTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var torso = body.GetBodyChildrenOfType(moyo, BodyPartType.Torso).First().Id;
            var vent = body.GetBodyOrganEntityComps<WGMoyoVentComponent>(moyo).Single().Owner;
            var heart = body.GetBodyOrganEntityComps<WGMoyoMacrochondriaComponent>(moyo).Single().Owner;
            Assert.That(body.RemoveOrgan(vent), "The vent would not come out.");
            Assert.That(SEntMan.HasComponent<WGMoyoPurgeComponent>(moyo), Is.False, "A Moyo without a vent kept its purge.");
            Assert.That(body.RemoveOrgan(heart), "The macrochondria would not come out.");

            var grownVent = SEntMan.SpawnAttachedTo("WGOrganMoyoVent", map.GridCoords);
            var grownHeart = SEntMan.SpawnAttachedTo(GrownHeart, map.GridCoords);
            Assert.That(body.InsertOrgan(torso, grownVent, "vent"), "The grown vent would not go in.");
            Assert.That(body.InsertOrgan(torso, grownHeart, "heart"), "The grown macrochondria would not go in.");
            Assert.That(SEntMan.HasComponent<WGMoyoPurgeComponent>(moyo), "A grown vent gave the body no purge.");
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo), Is.LessThan(0.5f), $"Grown Moyo organs cost the Moyo {toxin.GetLoad(moyo)} toxin.");
                Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, "The Moyo is rejecting its own kind of organ.");
                Assert.That(body.GetBodyOrganEntityComps<WGMoyoMacrochondriaComponent>(moyo).Count(), Is.EqualTo(1), "The grown macrochondria is not in the body.");
            });
        });
    }

    /// <summary>
    /// The head never grows back. A hollow one from the biofabricator, sewn onto the dead body, wears the antennae and
    /// the markings the lost head did at once and has its eyes drawn again; the patient's own deep-core and eyes go
    /// in and the Moyo comes back. A bio-synthetic hollow head adapts to any host and knows nothing of this one.
    /// </summary>
    [Test]
    public async Task HollowHeadWearsWhatTheLostHeadDidTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var wolfmedBody = server.System<WolfmedBodySystem>();
        var regrowth = server.System<WGMoyoRegrowthSystem>();
        var mobState = server.System<MobStateSystem>();
        var rejuvenate = server.System<RejuvenateSystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default, other = default, head = default, hollow = default, synthetic = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            other = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            foreach (var patient in new[] { moyo, other })
            {
                var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(patient);
                var growth = SEntMan.GetComponent<WGMoyoRegrowthComponent>(patient);
                var torso = body.GetBodyChildrenOfType(patient, BodyPartType.Torso).First().Id;
                var own = body.GetBodyChildrenOfType(patient, BodyPartType.Head).First().Id;

                // The antennae every Moyo starts with and a cheek marking, carried by the head as a profile's would
                // be, and on the body's record.
                Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.HeadTop, Antennae, out _), "A Moyo no longer starts with antennae.");
                SEntMan.EnsureComponent<BodyPartAppearanceComponent>(own);
                body.ModifyMarkings(patient, own, humanoid, HumanoidVisualLayers.Head, Cheeks);
                Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.Head, Cheeks, out _), "The cheek marking did not go on.");
                regrowth.Snapshot((patient, growth), SEntMan.GetComponent<BodyComponent>(patient));
                Assert.That(growth.Markings.GetValueOrDefault(HumanoidVisualLayers.HeadTop)?.Select(m => m.MarkingId), Does.Contain(Antennae),
                    "The body's record of the head does not carry the antennae.");

                // The head comes off, with the deep-core and the eyes in it.
                Assert.That(wolfmedBody.TryDetachPart(own), "The Moyo's head would not come off.");
                Assert.Multiple(() =>
                {
                    Assert.That(mobState.IsDead(patient), "A Moyo lived without its head.");
                    Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.HeadTop, Antennae, out _), Is.False, "The lost head left its antennae on the body.");
                });

                var replacement = SEntMan.SpawnAttachedTo(patient == moyo ? HollowHead : "BioSynthHeadEmpty", map.GridCoords);
                Assert.That(body.AttachPart(torso, "head", replacement), "The new head would not go on.");
                if (patient == moyo)
                    (head, hollow) = (own, replacement);
                else
                    synthetic = replacement;
            }
        });

        // Both bodies are dead; the Moyo head is dressed all the same, within the second.
        await Pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(moyo);
            var growth = SEntMan.GetComponent<WGMoyoRegrowthComponent>(moyo);
            var carried = SEntMan.GetComponent<BodyPartAppearanceComponent>(hollow).Markings;
            Assert.Multiple(() =>
            {
                Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.HeadTop, Antennae, out var antennae), "The hollow head went on without the antennae.");
                Assert.That(antennae?.MarkingColors.All(color => color.A > 0.99f), Is.True, "A head put on by hand should wear its antennae at once, not fade them in.");
                Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.Head, Cheeks, out _), "The hollow head went on without the head's markings.");
                Assert.That(carried.GetValueOrDefault(HumanoidVisualLayers.HeadTop)?.Select(m => m.MarkingId), Does.Contain(Antennae),
                    "The hollow head does not carry the antennae as its own.");
                Assert.That(growth.Fading, Is.Empty, "A head put on by hand is fading in as a regrown limb does.");
                Assert.That(Hidden(humanoid, HumanoidVisualLayers.Eyes), Is.False, "The new head has no eyes drawn on it.");
                Assert.That(Hidden(humanoid, HumanoidVisualLayers.HeadTop), Is.False, "The antennae are back but their layer is hidden.");
            });

            // A bio-synthetic head is anyone's: it is not rejected, and it does not take this Moyo's look.
            var bare = SEntMan.GetComponent<HumanoidAppearanceComponent>(other);
            Assert.That(bare.MarkingSet.TryGetMarking(MarkingCategories.HeadTop, Antennae, out _), Is.False,
                "A bio-synthetic head grew a Moyo's antennae.");

            // The patient's own deep-core and eyes go into the hollow head, and the Moyo comes back.
            foreach (var (organ, component) in body.GetPartOrgans(head).ToList())
            {
                var slot = component.SlotId;
                Assert.That(body.RemoveOrgan(organ), $"The {slot} would not come out of the lost head.");
                Assert.That(body.InsertOrgan(hollow, organ, slot), $"The hollow head has no place for the {slot}.");
            }

            Assert.That(body.GetPartOrgans(hollow).Count(), Is.EqualTo(2), "The deep-core and the eyes are not both in the new head.");
            rejuvenate.PerformRejuvenate(moyo);
            Assert.That(mobState.IsDead(moyo), Is.False, "A Moyo with its deep-core in a grown head stayed dead.");
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo), Is.LessThan(0.5f), $"A grown Moyo head cost the Moyo {toxin.GetLoad(moyo)} toxin.");
                Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, "The Moyo is rejecting a Moyo head.");
                Assert.That(humanoid.MarkingSet.TryGetMarking(MarkingCategories.HeadTop, Antennae, out _), "The antennae did not outlast the body coming back.");
            });
        });

        static bool Hidden(HumanoidAppearanceComponent humanoid, HumanoidVisualLayers layer) =>
            humanoid.PermanentlyHidden.Contains(layer) || humanoid.HiddenLayers.ContainsKey(layer);
    }
}
