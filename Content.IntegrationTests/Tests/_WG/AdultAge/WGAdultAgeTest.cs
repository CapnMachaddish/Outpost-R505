#nullable enable
using System.Linq;
using Content.Shared._WG.AdultAge;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AdultAge;

/// <summary>No species lets a character be younger than 18: not by its data, a saved profile, or a random character.</summary>
[TestFixture]
[TestOf(typeof(WGAdultAge))]
public sealed class WGAdultAgeTest
{
    [Test]
    public async Task NoCharacterIsUnder18()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var species = proto.EnumeratePrototypes<SpeciesPrototype>().ToList();
            Assert.That(species, Is.Not.Empty);

            Assert.Multiple(() =>
            {
                foreach (var sp in species)
                {
                    // The data itself, so nothing reading the prototype directly sees a lower minimum.
                    Assert.That(sp.MinAge, Is.GreaterThanOrEqualTo(WGAdultAge.Minimum), $"{sp.ID} has a minimum age under 18.");

                    // A saved profile with a child's age is kept at 18.
                    var saved = (HumanoidCharacterProfile) HumanoidCharacterProfile.DefaultWithSpecies(sp.ID).WithAge(5)
                        .Validated(pair.Player!, IoCManager.Instance!);
                    Assert.That(saved.Age, Is.GreaterThanOrEqualTo(WGAdultAge.Minimum), $"{sp.ID} saved a profile under 18.");
                }

                // Random characters, from IPCs and cyborgs to humans, are never under 18.
                foreach (var id in new[] { "IPC", "Synth", "Cyborg", "Protogen", "Human" })
                {
                    if (!proto.HasIndex<SpeciesPrototype>(id))
                        continue;

                    for (var i = 0; i < 50; i++)
                    {
                        Assert.That(HumanoidCharacterProfile.RandomWithSpecies(id).Age, Is.GreaterThanOrEqualTo(WGAdultAge.Minimum),
                            $"A random {id} was under 18.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
