#nullable enable
using System.Collections.Generic;
using System.IO;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Prototypes;
using Content.Shared._DV.TapeRecorder;
using Content.Shared._DV.TapeRecorder.Components;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._EinsteinEngines.Language.Components.Translators;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Prototypes;

/// <summary>What was saved speaking RobotTalk loads speaking the language it was merged into.</summary>
[TestFixture]
[TestOf(typeof(WGLegacyLanguageSystem))]
public sealed class WGLegacyLanguageTest
{
    private const string Old = "RobotTalk";
    private const string Basic = "TauCetiBasic";
    private static readonly ProtoId<LanguagePrototype> Machine = "Machine";
    private static readonly ProtoId<LanguagePrototype>[] Both = { Basic, Machine };

    [Test]
    public async Task SavedShipIsTranslated()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var languages = server.System<LanguageSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var pda = entMan.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            languages.SetLanguage(pda, Machine);

            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(map.Grid.Owner, writer), Is.True);
            var yaml = writer.ToString();
            Assert.That(yaml, Does.Contain($"currentLanguage: {Machine.Id}").And.Contain($"- {Machine.Id}"));
            yaml = yaml.Replace($"currentLanguage: {Machine.Id}", $"currentLanguage: {Old}").Replace($"- {Machine.Id}", $"- {Old}");

            server.System<SharedMapSystem>().CreateMap(out var loadedMap);
            using var reader = new StringReader(yaml);
            Assert.That(loader.TryLoadGrid(loadedMap, reader, "legacy-language-test", out var loaded), Is.True);

            EntityUid? found = null;
            var children = entMan.GetComponent<TransformComponent>(loaded!.Value.Owner).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID == "PassengerPDA")
                    found = child;
            }

            Assert.That(found, Is.Not.Null, "the PDA didn't load");
            Assert.Multiple(() =>
            {
                Assert.That(languages.GetSpokenLanguages(found!.Value), Is.EqualTo(Both));
                Assert.That(languages.GetUnderstoodLanguages(found.Value), Is.EqualTo(Both));
                Assert.That(languages.GetLanguage(found.Value).ID, Is.EqualTo(Machine.Id));
            });

            server.System<SharedMapSystem>().DeleteMap(loadedMap);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task KnowledgeTranslatorsAndTapesAreTranslated()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var saved = entMan.SpawnAttachedTo(null, map.GridCoords);
            var knowledge = new LanguageKnowledgeComponent
            {
                SpokenLanguages = new List<ProtoId<LanguagePrototype>> { Basic, Machine, Old },
                UnderstoodLanguages = new List<ProtoId<LanguagePrototype>> { Basic, Old },
            };
            var translator = new HandheldTranslatorComponent
            {
                RequiredLanguages = new List<ProtoId<LanguagePrototype>> { Old },
            };
            var intrinsic = new IntrinsicTranslatorComponent { SpokenLanguages = new List<ProtoId<LanguagePrototype>> { Basic, Old } };
            var implant = new TranslatorImplantComponent { UnderstoodLanguages = new List<ProtoId<LanguagePrototype>> { Basic, Old } };
            var tape = new TapeCassetteComponent();
#pragma warning disable RA0002 // What a save made before the languages were merged holds.
            tape.RecordedData.Add(new TapeCassetteRecordedMessage(0f, "MAIA", "Robotic", "beep") { Language = Old });
#pragma warning restore RA0002
            entMan.AddComponent(saved, knowledge);
            entMan.AddComponent(saved, translator);
            entMan.AddComponent(saved, intrinsic);
            entMan.AddComponent(saved, implant);
            entMan.AddComponent(saved, tape);

            Assert.Multiple(() =>
            {
                Assert.That(knowledge.SpokenLanguages, Is.EqualTo(Both), "a language is there twice");
                Assert.That(knowledge.UnderstoodLanguages, Is.EqualTo(Both));
                Assert.That(translator.RequiredLanguages, Is.EqualTo(new[] { Machine }));
                Assert.That(intrinsic.SpokenLanguages, Is.EqualTo(Both));
                Assert.That(implant.UnderstoodLanguages, Is.EqualTo(Both));
                Assert.That(tape.RecordedData[0].Language, Is.EqualTo(Machine.Id));
            });
        });

        await pair.CleanReturnAsync();
    }
}
