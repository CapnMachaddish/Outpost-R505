using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Client._WG.Humanoid;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Cooking;
using Content.Server._WG.MeridianTraits;
using Content.Server.Speech;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Guidebook;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Content.Shared.Spider;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>Settings that races had and that did nothing, because another value or list replaced them.</summary>
[TestFixture]
public sealed class SpeciesSettingsTest
{
    [Test]
    public async Task AcidReachesEveryRace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var missing = new List<string>();
            foreach (var species in server.ProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart))
            {
                var mob = server.ProtoMan.Index<EntityPrototype>(species.Prototype);
                if (!mob.TryComp<ReactiveComponent>(out var reactive, factory)
                    || reactive.ReactiveGroups is not { } groups
                    || !groups.TryGetValue("Acidic", out var methods)
                    || !methods.Contains(ReactionMethod.Touch))
                    missing.Add(species.ID);
            }

            Assert.That(missing, Is.Empty, "Splashed acid does nothing to these races.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryRaceHasItsCreatorTextAndGuide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var loc = client.ResolveDependency<ILocalizationManager>();
            var resources = client.ResolveDependency<IResourceManager>();
            var parser = client.ResolveDependency<DocumentParsingManager>();
            var missing = new List<string>();
            foreach (var species in client.ProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart))
            {
                if (!loc.HasString(species.Name))
                    missing.Add($"{species.ID} (name)");
                if (string.IsNullOrWhiteSpace(WolfgateSpeciesPicker.Summary(species)))
                    missing.Add($"{species.ID} (summary)");

                if (!client.ProtoMan.TryIndex<GuideEntryPrototype>(species.ID, out var guide))
                {
                    missing.Add($"{species.ID} (guide)");
                    continue;
                }

                if (!resources.TryContentFileRead(guide.Text, out var stream))
                {
                    missing.Add($"{species.ID} (guide page file)");
                    continue;
                }

                using var reader = new StreamReader(stream);
                var page = reader.ReadToEnd();
                if (string.IsNullOrWhiteSpace(page)
                    || !parser.TryAddMarkup(new Document(), WGGuidePageSource.ToMarkup(page, guide.Text)))
                    missing.Add($"{species.ID} (guide page text)");
            }

            Assert.That(missing, Is.Empty, "The character creator shows nothing for these.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RacesHaveWhatTheirPrototypesSet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            foreach (var (mob, acceleration) in new[] { ("MobHarpy", 2.5f), ("MobResomi", 2.5f), ("MobMoth", 1.5f), ("MobHuman", 1f) })
            {
                var body = entMan.SpawnAttachedTo(mob, map.GridCoords);
                Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(body).WeightlessAcceleration, Is.EqualTo(acceleration), $"{mob} in zero gravity.");
            }

            var arachnid = entMan.SpawnAttachedTo("MobArachnid", map.GridCoords);
            Assert.That(entMan.HasComponent<IgnoreSpiderWebComponent>(arachnid), Is.True, "Webs slow an Arachnid.");

            var chitinid = entMan.SpawnAttachedTo("MobChitinid", map.GridCoords);
            var languages = entMan.GetComponent<LanguageKnowledgeComponent>(chitinid);
            Assert.That(languages.SpokenLanguages.Select(l => l.ToString()), Is.EquivalentTo(new[] { "TauCetiBasic", "Chittin" }));

            var meals = server.System<WGMealSystem>();
            Assert.That(meals.NormalTemperature(entMan.SpawnAttachedTo("MobAvali", map.GridCoords)), Is.EqualTo(261f).Within(0.01f), "A warming meal would overheat an Avali.");
            Assert.That(meals.NormalTemperature(entMan.SpawnAttachedTo("MobHuman", map.GridCoords)), Is.EqualTo(310.15f).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AvianTraitsSquawkNowAndThen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var bird = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.AddComponent<WGSquawkAccentComponent>(bird);
            var squawks = 0;
            for (var i = 0; i < 2000; i++)
            {
                var ev = new AccentGetEvent(bird, "Pass the salt.");
                entMan.EventBus.RaiseLocalEvent(bird, ev);
                Assert.That(ev.Message, Does.StartWith("Pass the salt."));
                if (ev.Message.Length > "Pass the salt.".Length)
                    squawks++;
            }

            // One line in twenty, so about 100.
            Assert.That(squawks, Is.InRange(40, 200));
        });
        await pair.CleanReturnAsync();
    }
}
