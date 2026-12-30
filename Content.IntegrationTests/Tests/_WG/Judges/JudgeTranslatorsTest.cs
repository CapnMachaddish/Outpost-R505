#nullable enable
using System.Linq;
using Content.Shared._EinsteinEngines.Language.Components.Translators;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Judges;

/// <summary>Judges may start with translators, but none for Sol Common, the TSF's own language.</summary>
[TestFixture]
public sealed class JudgeTranslatorsTest
{
    private static readonly ProtoId<LoadoutGroupPrototype> Group = "WGJudgeTranslators";

    [Test]
    public async Task NoJudgeTranslatorCarriesSolCommon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var items = server.ProtoMan.Index(Group).Loadouts
                .SelectMany(id => server.ProtoMan.Index(id).Storage.Values.SelectMany(stored => stored))
                .ToList();
            var translators = 0;
            foreach (var item in items)
            {
                if (!server.ProtoMan.Index<EntityPrototype>(item).TryComp<HandheldTranslatorComponent>(out var translator, factory))
                    continue;

                translators++;
                var languages = translator.SpokenLanguages.Concat(translator.UnderstoodLanguages).Select(language => language.Id);
                Assert.That(languages, Does.Not.Contain("SolCommon"), $"{item} gives a judge Sol Common.");
            }

            Assert.That(translators, Is.GreaterThan(0), "No translator to check.");
        });

        await pair.CleanReturnAsync();
    }
}
