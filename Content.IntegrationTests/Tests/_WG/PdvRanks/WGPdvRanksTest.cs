using System.Collections.Generic;
using System.Linq;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PdvRanks;

/// <summary>Every PDV rank in the loadout menu has a Fluent name the client can show.</summary>
[TestFixture]
public sealed class WGPdvRanksTest
{
    [Test]
    public async Task RankNamesResolveOnTheClient()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var protos = client.ResolveDependency<IPrototypeManager>();
        var loc = client.ResolveDependency<ILocalizationManager>();

        await client.WaitAssertion(() =>
        {
            var ranks = protos.EnumeratePrototypes<LoadoutGroupPrototype>()
                .Where(g => g.ID.StartsWith("WGPdvRanks"))
                .SelectMany(g => g.Loadouts)
                .Select(l => protos.Index(l).Name)
                .Distinct()
                .ToList();
            Assert.That(ranks, Is.Not.Empty);
            foreach (var name in ranks)
                Assert.That(loc.TryGetString(name, out _), Is.True, name);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Rahkshan and the Artificer pick from one ladder, so hours on either job, or both, unlock it.</summary>
    [Test]
    public async Task ArtificerHoursUnlockTheEnlistedRanks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var effect = (JobRequirementLoadoutEffect) protos.Index<LoadoutEffectGroupPrototype>("WGPdvRakhshan30h").Effects[0];

            bool Unlocks(double rahkshan, double artificer) => effect.Requirement.Check(server.EntMan, protos, null,
                new Dictionary<string, TimeSpan>
                {
                    ["JobPirate"] = TimeSpan.FromHours(rahkshan),
                    ["JobWGPdvArtificer"] = TimeSpan.FromHours(artificer),
                }, out _);

            Assert.Multiple(() =>
            {
                Assert.That(Unlocks(0, 29), Is.False);
                Assert.That(Unlocks(0, 30), Is.True, "Artificer hours must count.");
                Assert.That(Unlocks(30, 0), Is.True, "Rahkshan hours must still count.");
                Assert.That(Unlocks(15, 15), Is.True, "Hours on both must add up.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
