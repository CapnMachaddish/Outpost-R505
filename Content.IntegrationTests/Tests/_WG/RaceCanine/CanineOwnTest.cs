#nullable enable
using System.Linq;
using Content.Shared.Dataset;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Speech;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceCanine;

/// <summary>Canines have their own names and words, and don't get what sets the Vulpkanin apart.</summary>
[TestFixture]
public sealed class CanineOwnTest
{
    /// <summary>The Vulpkanin's nose and digging, by name, as they may not be in the game yet.</summary>
    private static readonly string[] VulpkaninOnly = { "WGNose", "WGScentTracker", "WGPawDigger", "WGTruffleNose" };

    [Test]
    public async Task HasItsOwnNamesAndWords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var species = protos.Index<SpeciesPrototype>("WGCanine");
            var first = protos.Index<DatasetPrototype>(species.FemaleFirstNames).Values;
            var last = protos.Index<DatasetPrototype>(species.LastNames).Values;
            var name = server.System<NamingSystem>().GetName("WGCanine", Gender.Female);
            Assert.That(first.Any(f => last.Any(l => name == $"{f} {l}")), Is.True, $"{name} is not from the Canine lists");
            Assert.That(species.LastNames, Is.Not.EqualTo(protos.Index<SpeciesPrototype>("Vulpkanin").LastNames));

            var mob = protos.Index<EntityPrototype>("WGMobCanine");
            Assert.That(mob.TryComp<SpeechComponent>(out var speech, factory), Is.True);
            Assert.That(speech!.SpeechVerb.ToString(), Is.EqualTo("WGCanine"));
            foreach (var component in VulpkaninOnly)
            {
                Assert.That(mob.Components.ContainsKey(component), Is.False, $"Canines have the Vulpkanin's {component}");
            }
        });

        await pair.CleanReturnAsync();
    }
}
