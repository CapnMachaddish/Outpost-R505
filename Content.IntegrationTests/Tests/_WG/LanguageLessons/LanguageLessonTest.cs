using System.Numerics;
using Content.IntegrationTests.Tests._WG.RaceHuman;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.LanguageLessons;
using Content.Server._WG.PlayerAsk;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.LanguageLessons;

/// <summary>Three spaced lessons with a willing native speaker teach a Human to understand one language a round.</summary>
[TestFixture]
[TestOf(typeof(WGLanguageLessonSystem))]
public sealed class LanguageLessonTest
{
    private const string Alert = "WGLanguageLesson";
    private const string Language = "Draconic";
    private const string OtherLanguage = "Canilunzt";

    [Test]
    public async Task ThreeLessonsTeachOneLanguage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var lessons = entMan.System<WGLanguageLessonSystem>();
        var languages = entMan.System<LanguageSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();

        EntityUid pupil = default, teacher = default;
        WGLessonRules rules = null;
        await server.WaitAssertion(() =>
        {
            pupil = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            teacher = entMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(1f, 0f)));
            VacuumProof.Protect(entMan, pupil);
            VacuumProof.Protect(entMan, teacher);
            server.PlayerMan.SetAttachedEntity(pair.Player, pupil);

            rules = entMan.GetComponent<WGLanguageLearnerComponent>(pupil).Rules;
            Assert.That(rules.Lessons, Is.EqualTo(3));
            Assert.That(rules.Length, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(rules.Spacing, Is.EqualTo(TimeSpan.FromMinutes(5)));
            rules.Length = TimeSpan.FromSeconds(1);
            rules.Spacing = TimeSpan.FromSeconds(2);

            var vox = entMan.SpawnAttachedTo("MobVox", map.GridCoords);
            Assert.That(lessons.CanTeach(vox, "NewKinPidgin", rules), Is.False, "a language no trait sells can be taught");
            languages.AddLanguage(vox, Language);
            Assert.That(lessons.CanTeach(vox, Language, rules), Is.False, "someone not born to it can teach it");
            entMan.DeleteEntity(vox);
        });
        await pair.RunTicksSync(5);

        for (var i = 0; i < 3; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(languages.CanUnderstand(pupil, Language), Is.False);
                Assert.That(lessons.TryRequest(pupil, pupil, teacher, Language, rules), Is.True);
                Assert.That(ask.TryAccept(teacher, Alert), Is.True);
                Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.True, "no lesson began");
            });
            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(lessons.GetRecord(pupil)?.Lessons, Is.EqualTo(i + 1));
                Assert.That(lessons.TryRequest(pupil, pupil, teacher, Language, rules), Is.False, "no wait between lessons");
            });
            await pair.RunSeconds(2);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(languages.CanUnderstand(pupil, Language), Is.True, "three lessons taught nothing");
            Assert.That(languages.CanSpeak(pupil, Language), Is.False, "the pupil speaks it");

            var other = entMan.SpawnAttachedTo("MobVulpkanin", map.GridCoords);
            Assert.That(lessons.CanTeach(other, "Canilunzt", rules), Is.True);
            Assert.That(lessons.TryRequest(pupil, pupil, other, "Canilunzt", rules), Is.False, "a second language in one round");

            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player, body);
            Assert.That(languages.CanUnderstand(body, Language), Is.True, "the player forgot the language in a new body");
            Assert.That(languages.CanUnderstand(pupil, Language), Is.False, "the old body kept the language");
            Assert.That(languages.CanUnderstand(pupil, "TauCetiBasic"), Is.True, "the old body lost what it knew");
            Assert.That(lessons.TryRequest(body, body, other, "Canilunzt", rules), Is.False, "a new body started a new language");

            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnotherPlayerInTheBodyGetsNothingFromTheLesson()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var lessons = entMan.System<WGLanguageLessonSystem>();
        var languages = entMan.System<LanguageSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var other = await server.AddDummySession("other");

        // The other player is one lesson short of a language of their own, so a lesson too many would show.
        EntityUid student = default, vulpkanin = default;
        await server.WaitPost(() =>
        {
            student = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            vulpkanin = entMan.SpawnAttachedTo("MobVulpkanin", map.GridCoords.Offset(new Vector2(1f, 0f)));
            VacuumProof.Protect(entMan, student);
            VacuumProof.Protect(entMan, vulpkanin);
            server.PlayerMan.SetAttachedEntity(other, student);
        });
        for (var i = 0; i < 2; i++)
        {
            await server.WaitAssertion(() =>
            {
                var rules = entMan.GetComponent<WGLanguageLearnerComponent>(student).Rules;
                rules.Length = TimeSpan.FromSeconds(1);
                rules.Spacing = TimeSpan.Zero;
                Assert.That(lessons.TryRequest(student, student, vulpkanin, OtherLanguage, rules), Is.True);
                Assert.That(ask.TryAccept(vulpkanin, Alert), Is.True);
            });
            await pair.RunSeconds(1.5f);
        }

        EntityUid pupil = default;
        await server.WaitAssertion(() =>
        {
            pupil = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var teacher = entMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(1f, 0f)));
            VacuumProof.Protect(entMan, pupil);
            VacuumProof.Protect(entMan, teacher);
            server.PlayerMan.SetAttachedEntity(pair.Player, pupil);

            var rules = entMan.GetComponent<WGLanguageLearnerComponent>(pupil).Rules;
            rules.Length = TimeSpan.FromSeconds(1);
            Assert.That(lessons.TryRequest(pupil, pupil, teacher, Language, rules), Is.True);
            Assert.That(ask.TryAccept(teacher, Alert), Is.True);
            Assert.That(lessons.GetRecord(student)?.Lessons, Is.EqualTo(2));
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
            server.PlayerMan.SetAttachedEntity(other, pupil);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "the lesson goes on for someone else");
            var record = lessons.GetRecord(pupil);
            Assert.That(record.Language.Id, Is.EqualTo(OtherLanguage));
            Assert.That(record.Lessons, Is.EqualTo(2), "someone else got the credit");
            Assert.That(record.Progress, Is.EqualTo(2f / 3f).Within(0.001f));
            Assert.That(record.Learned, Is.False);
            Assert.That(entMan.HasComponent<WGTaughtLanguageComponent>(pupil), Is.False);
            Assert.That(languages.CanUnderstand(pupil, Language), Is.False);
            Assert.That(languages.CanUnderstand(pupil, OtherLanguage), Is.False);
            server.PlayerMan.SetAttachedEntity(other, null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Nothing begins a lesson again after a wait, so rules can't ask for both.</summary>
    [Test]
    public async Task LessonsThatGoOnHaveNoWaitBetweenThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var factory = server.ResolveDependency<IComponentFactory>();
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.TryComp<WGLanguageTutorComponent>(out var tutor, factory))
                        Assert.That(GoesOnAfterAWait(tutor.Rules), Is.False, $"{proto.ID} as a tutor");
                    if (proto.TryComp<WGLanguageLearnerComponent>(out var learner, factory))
                        Assert.That(GoesOnAfterAWait(learner.Rules), Is.False, $"{proto.ID} as a learner");
                }
            });

            static bool GoesOnAfterAWait(WGLessonRules rules) => rules.GoesOn && rules.Spacing > TimeSpan.Zero;
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MovingTeacherEndsTheLesson()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid pupil = default, teacher = default;
        await server.WaitAssertion(() =>
        {
            pupil = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            teacher = entMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(1f, 0f)));
            VacuumProof.Protect(entMan, pupil);
            VacuumProof.Protect(entMan, teacher);
            server.PlayerMan.SetAttachedEntity(pair.Player, pupil);

            var rules = entMan.GetComponent<WGLanguageLearnerComponent>(pupil).Rules;
            var other = entMan.SpawnAttachedTo("MobVulpkanin", map.GridCoords);
            Assert.That(entMan.System<WGLanguageLessonSystem>().TryRequest(pupil, pupil, other, "Canilunzt", rules), Is.True);
            Assert.That(entMan.System<WGLanguageLessonSystem>().TryRequest(pupil, pupil, teacher, Language, rules), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(other, Alert), Is.False, "the first request was still open");
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(teacher, Alert), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(teacher, map.GridCoords.Offset(new Vector2(0f, 1f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGLessonComponent>(pupil), Is.False, "the lesson went on without the teacher standing still");
            Assert.That(entMan.System<WGLanguageLessonSystem>().GetRecord(pupil), Is.Null, "a broken lesson counted");
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });

        await pair.CleanReturnAsync();
    }
}
