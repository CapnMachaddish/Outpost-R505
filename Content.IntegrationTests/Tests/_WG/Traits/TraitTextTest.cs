using System.Linq;
using Content.Shared.Traits;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Traits;

/// <summary>The names and descriptions on the character creator's trait cards have no broken characters.</summary>
[TestFixture]
public sealed class TraitTextTest
{
    /// <summary>What a byte that isn't valid text is saved as; the game draws it as a box or a question mark.</summary>
    private const char BrokenCharacter = '\uFFFD';

    [Test]
    public async Task TraitTextHasNoBrokenCharacters()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var loc = client.ResolveDependency<ILocalizationManager>();
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            var broken = prototypes.EnumeratePrototypes<TraitPrototype>()
                .Where(trait => loc.GetString(trait.Name).Contains(BrokenCharacter) ||
                    trait.Description is { } description && loc.GetString(description).Contains(BrokenCharacter))
                .Select(trait => trait.ID);
            Assert.That(broken, Is.Empty);
            Assert.That(loc.GetString("trait-deuteranopia-desc"), Does.Contain("red-green colour blindness"));
        });
        await pair.CleanReturnAsync();
    }
}
