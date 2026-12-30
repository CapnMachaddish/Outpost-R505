#nullable enable
using System.Linq;
using Content.Shared._WG.Allergies;
using Content.Shared._WG.Traits;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Allergies;

/// <summary>Omnizine is an allergen that costs no point, so it goes on top of three others.</summary>
[TestFixture]
public sealed class WGOmnizineAllergyTest
{
    private const string Omnizine = "WGAllergyOmnizine";

    [Test]
    public async Task OmnizineCostsNoPoint()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            Assert.That(prototypes.TryIndex<TraitPrototype>(Omnizine, out var trait), Is.True, "no omnizine allergy");
            Assert.That(trait!.Cost, Is.Zero);
            Assert.That(trait.Effects.OfType<WGAllergyEffect>().Single().Allergens.Select(id => id.ToString()), Is.EqualTo(new[] { "Omnizine" }));
            Assert.That(prototypes.EnumeratePrototypes<WGTraitLayoutPrototype>().SelectMany(layout => layout.Groups)
                .Count(group => group.Traits.Any(id => id == Omnizine)), Is.EqualTo(1), "it isn't on the Allergies tab");

            ProtoId<TraitPrototype>[] picks = { "WGAllergyDairy", "WGAllergyEgg", "WGAllergySoy", Omnizine };
            var profile = new HumanoidCharacterProfile();
            foreach (var pick in picks)
                profile = profile.WithTraitPreference(pick, prototypes);

            Assert.That(profile.TraitPreferences, Is.EquivalentTo(picks), "it took one of the three points");
            Assert.That(profile.GetValidTraits(profile.TraitPreferences, prototypes), Is.EquivalentTo(picks), "a saved character lost one");
        });

        await pair.CleanReturnAsync();
    }
}
