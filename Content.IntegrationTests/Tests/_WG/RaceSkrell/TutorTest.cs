#nullable enable
using System;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.LanguageLessons;
using Content.Server._WG.PlayerAsk;
using Content.Shared.Buckle;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell teaches anyone a language it knows while both sit, one pupil at a time, and nothing learned is lost.</summary>
[TestFixture]
[TestOf(typeof(WGLanguageLessonSystem))]
public sealed class TutorTest
{
    private const string Alert = "WGTutorLesson";
    private const string Skrellian = "WGSkrellian";
    private const string Pupil = "MobReptilian";

    [Test]
    public async Task SittingTogetherTeachesALanguage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var lessons = entMan.System<WGLanguageLessonSystem>();
        var languages = entMan.System<LanguageSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var buckle = entMan.System<SharedBuckleSystem>();

        EntityUid pupil = default, tutor = default, pupilChair = default;
        WGLessonRules rules = default!;
        await server.WaitAssertion(() =>
        {
            pupilChair = SkrellTestKit.Place(entMan, map, "Chair", 1, 1);
            var tutorChair = SkrellTestKit.Place(entMan, map, "Chair", 2, 1);
            pupil = SkrellTestKit.PlaceSafe(entMan, map, Pupil, 1, 1);
            tutor = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 2, 1);
            server.PlayerMan.SetAttachedEntity(pair.Player, pupil);

            rules = entMan.GetComponent<WGLanguageTutorComponent>(tutor).Rules;
            Assert.That(rules.Length * rules.Lessons, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(rules.Range, Is.EqualTo(2f));
            rules.Length = TimeSpan.FromSeconds(1);
            rules.Lessons = 4;

            Assert.That(lessons.CanTeach(tutor, Skrellian, rules), Is.True);
            Assert.That(lessons.CanTeach(tutor, "Bubblish", rules), Is.True);
            Assert.That(lessons.CanTeach(tutor, "TauCetiBasic", rules), Is.False, "it can undo a Foreigner's drawback");
            Assert.That(lessons.CanTeach(tutor, "Draconic", rules), Is.False, "it teaches what it doesn't know");
            languages.AddLanguage(tutor, "Draconic");
            languages.AddLanguage(tutor, "SolCommon");
            Assert.That(lessons.CanTeach(tutor, "Draconic", rules), Is.True, "a language from a trait can't be taught");
            Assert.That(lessons.CanTeach(tutor, "SolCommon", rules), Is.False, "a faction's language can be taught");

            Assert.That(lessons.TryRequest(tutor, pupil, tutor, Skrellian, rules), Is.False, "a lesson began on foot");
            Assert.That(buckle.TryBuckle(tutor, tutor, tutorChair), Is.True);
            Assert.That(lessons.TryRequest(tutor, pupil, tutor, Skrellian, rules), Is.False, "a lesson began with the pupil on foot");
            Assert.That(buckle.TryBuckle(pupil, pupil, pupilChair), Is.True);
            Assert.That(lessons.TryRequest(tutor, pupil, tutor, Skrellian, rules), Is.True);
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "it began before the pupil agreed");
            Assert.That(ask.TryAccept(pupil, Alert), Is.True);
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.True, "no lesson began");
        });
        await pair.RunSeconds(2.5f);

        // Getting up keeps what was learned so far.
        await server.WaitAssertion(() =>
        {
            Assert.That(lessons.GetRecord(pupil)?.Lessons, Is.EqualTo(2), "it didn't go on by itself");
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.True);
            buckle.Unbuckle(pupil, pupil);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "it goes on with the pupil on foot");
            Assert.That(languages.CanUnderstand(pupil, Skrellian), Is.False);
            Assert.That(buckle.TryBuckle(pupil, pupil, pupilChair), Is.True);
            Assert.That(lessons.TryRequest(tutor, pupil, tutor, Skrellian, rules), Is.True, "it can't be picked up again");
            Assert.That(ask.TryAccept(pupil, Alert), Is.True);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(languages.CanUnderstand(pupil, Skrellian), Is.True, "nothing was learned");
            Assert.That(languages.CanSpeak(pupil, Skrellian), Is.False, "the pupil speaks it");
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "the lesson goes on after the last one");
            Assert.That(lessons.TryRequest(tutor, pupil, tutor, "Bubblish", rules), Is.True, "the tutor learns that the pupil had a lesson");
            Assert.That(ask.TryAccept(pupil, Alert), Is.True);
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "a second language in one round");
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What a pupil knows already, or that nobody plays them, doesn't show before they agree.</summary>
    [Test]
    public async Task TheTutorHearsNothingOfThePupilsReasons()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var lessons = entMan.System<WGLanguageLessonSystem>();
            var ask = entMan.System<WGPlayerAskSystem>();
            var buckle = entMan.System<SharedBuckleSystem>();
            var pupil = SkrellTestKit.PlaceSafe(entMan, map, Pupil, 1, 1);
            var tutor = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 2, 1);
            var nobody = SkrellTestKit.PlaceSafe(entMan, map, Pupil, 3, 1);
            Assert.That(buckle.TryBuckle(pupil, pupil, SkrellTestKit.Place(entMan, map, "Chair", 1, 1)), Is.True);
            Assert.That(buckle.TryBuckle(tutor, tutor, SkrellTestKit.Place(entMan, map, "Chair", 2, 1)), Is.True);
            Assert.That(buckle.TryBuckle(nobody, nobody, SkrellTestKit.Place(entMan, map, "Chair", 3, 1)), Is.True);
            server.PlayerMan.SetAttachedEntity(pair.Player, pupil);
            entMan.System<LanguageSystem>().AddLanguage(pupil, Skrellian, addSpoken: false);
            var rules = entMan.GetComponent<WGLanguageTutorComponent>(tutor).Rules;

            Assert.That(lessons.TryRequest(tutor, nobody, tutor, Skrellian, rules), Is.True, "the tutor learns that nobody plays this one");
            Assert.That(lessons.TryRequest(tutor, pupil, tutor, Skrellian, rules), Is.True, "the tutor learns what the pupil understands");
            Assert.That(ask.TryAccept(pupil, Alert), Is.True);
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "a lesson in a language the pupil knows");
            Assert.That(lessons.TryRequest(pupil, pupil, tutor, Skrellian, rules), Is.False, "a pupil who asks isn't told their own reason");
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnePupilAtATime()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var lessons = entMan.System<WGLanguageLessonSystem>();
            var buckle = entMan.System<SharedBuckleSystem>();
            var pupil = SkrellTestKit.PlaceSafe(entMan, map, Pupil, 1, 1);
            var tutor = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 2, 1);
            var other = SkrellTestKit.PlaceSafe(entMan, map, Pupil, 3, 1);
            Assert.That(buckle.TryBuckle(pupil, pupil, SkrellTestKit.Place(entMan, map, "Chair", 1, 1)), Is.True);
            Assert.That(buckle.TryBuckle(tutor, tutor, SkrellTestKit.Place(entMan, map, "Chair", 2, 1)), Is.True);
            Assert.That(buckle.TryBuckle(other, other, SkrellTestKit.Place(entMan, map, "Chair", 3, 1)), Is.True);
            var rules = entMan.GetComponent<WGLanguageTutorComponent>(tutor).Rules;

            server.PlayerMan.SetAttachedEntity(pair.Player, pupil);
            Assert.That(lessons.TryRequest(tutor, pupil, tutor, Skrellian, rules), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(pupil, Alert), Is.True);
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.True);

            server.PlayerMan.SetAttachedEntity(pair.Player, other);
            Assert.That(lessons.TryRequest(tutor, other, tutor, Skrellian, rules), Is.False, "it teaches two at once");
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }
}
