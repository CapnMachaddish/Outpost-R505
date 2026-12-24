#nullable enable
using System.Linq;
using Content.Server._WG.RaceSkrell.Study;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceSkrell.Study;
using Content.Shared._WG.Traits.Conditions;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Guidebook;
using Content.Shared.Inventory;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell with a field of study names what is in it from close by, and tells no numbers and nothing hidden.</summary>
[TestFixture]
[TestOf(typeof(WGStudySystem))]
public sealed class StudyTest
{
    [Test]
    public async Task EveryNoteHasItsTextAndItsSubject()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var prototypes = server.ProtoMan;
            var notes = prototypes.EnumeratePrototypes<WGStudyNotePrototype>().ToArray();
            Assert.Multiple(() =>
            {
                foreach (var field in Enum.GetValues<WGStudyField>())
                {
                    Assert.That(notes.Count(note => note.Field == field), Is.GreaterThanOrEqualTo(15), $"{field} has too little to say");
                    Assert.That(prototypes.TryIndex<TraitPrototype>($"WGStudy{field}", out var trait), Is.True);
                    Assert.That(trait!.Cost, Is.Zero);
                    Assert.That(trait.MutuallyExclusiveTraits, Has.Count.EqualTo(4), $"{trait.ID} can be taken with another field");
                    Assert.That(trait.Conditions.OfType<IsSpeciesCondition>().Any(condition => condition.Species == "Skrell"), Is.True);
                }

                foreach (var note in notes)
                {
                    Assert.That(loc.TryGetString(note.Text, out var text), Is.True, $"{note.ID} has no text");
                    Assert.That(text?.Any(char.IsDigit), Is.False, $"{note.ID} gives a number");
                    Assert.That(note.Entities.Count + note.Wounds.Count, Is.Positive, $"{note.ID} is about nothing");
                    // A note may name a parent that is only there to be inherited from.
                    Assert.That(note.Entities.Where(id => !prototypes.HasMapping<EntityPrototype>(id)), Is.Empty, note.ID);
                    Assert.That(note.Wounds.Where(id => !prototypes.HasIndex(id)), Is.Empty, note.ID);
                    Assert.That(note.Lore is not { } lore || prototypes.HasIndex(lore), Is.True, $"{note.ID} opens a page that isn't there");
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADoctorNamesOnlyTheWoundsThatShow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var study = entMan.System<WGStudySystem>();
            var loc = server.ResolveDependency<ILocalizationManager>();
            var doctor = Scholar(entMan, map, WGStudyField.Medicine);
            var patient = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            Assert.That(study.Describe(doctor, patient).Text, Is.EqualTo(loc.GetString("wg-study-no-wounds")));

            var arm = entMan.System<SharedBodySystem>().GetBodyChildren(patient)
                .First(part => part.Component.PartType == BodyPartType.Arm).Id;
            entMan.System<WoundSystem>().CreateOrMergeWound(arm, "SlashWound", FixedPoint2.New(30));
            var name = loc.GetString("wound-name-slash");
            Assert.That(study.Describe(doctor, patient).Text, Does.Contain(name).And.Contain(loc.GetString("wg-study-medicine-cut")));

            var uniform = entMan.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(patient, uniform, "jumpsuit", true, true), Is.True);
            var covered = study.Describe(doctor, patient).Text;
            Assert.That(covered, Does.Not.Contain(name), "the doctor sees through a sleeve");
            Assert.That(covered, Does.Contain(loc.GetString("wg-study-covered")));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheirOwnFieldAndOnlyFromCloseBy()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var study = entMan.System<WGStudySystem>();
            var historian = Scholar(entMan, map, WGStudyField.History);
            var banner = SkrellTestKit.Place(entMan, map, "WGAsfBanner", 2, 1);
            var far = SkrellTestKit.Place(entMan, map, "WGAsfBanner", 6, 1);
            var ore = SkrellTestKit.Place(entMan, map, "GoldOre1", 1, 2);

            Assert.That(study.Describe(historian, banner).Lore, Is.EqualTo("WGAsf"), "no page of the lore book opens");
            Assert.That(study.IsSubject(WGStudyField.History, ore), Is.False);
            Assert.That(study.GetNote(WGStudyField.Stars, ore)?.ID, Is.EqualTo("WGStudyStarsGold"), "a kind of ore has no note from its parent");
            // Both reach their note through a parent that is abstract.
            var rock = SkrellTestKit.Place(entMan, map, "AsteroidRockBluespace", 3, 3);
            var carp = SkrellTestKit.Place(entMan, map, "MobCarp", 5, 3);
            Assert.That(study.GetNote(WGStudyField.Stars, rock)?.ID, Is.EqualTo("WGStudyStarsAsteroid"));
            Assert.That(study.GetNote(WGStudyField.Life, carp), Is.Not.Null);
            Assert.That(study.TryLook(historian, ore), Is.False, "a historian knows geology");
            Assert.That(study.TryLook(historian, far), Is.False, "it works across the room");
            Assert.That(study.TryLook(historian, banner), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    private static Entity<WGStudiedComponent> Scholar(IEntityManager entMan, TestMapData map, WGStudyField field)
    {
        var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
        var studied = entMan.AddComponent<WGStudiedComponent>(skrell);
        studied.Field = field;
        return (skrell, studied);
    }
}
