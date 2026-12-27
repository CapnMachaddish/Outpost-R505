#nullable enable
using System.Collections.Generic;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.StationRoles;

/// <summary>Report 2730: marines and engineers pick from one enlisted ladder, so hours on either job, or both, unlock it.</summary>
[TestFixture]
public sealed class WGTsfEnlistedRanksTest
{
    [TestCase("TsfmcMarinePfc", 10)]
    [TestCase("TsfmcMarineLCpl", 30)]
    [TestCase("TsfmcMarineCpl", 50)]
    [TestCase("TsfmcMarineSgt", 75)]
    public async Task EngineerHoursUnlockTheEnlistedRanks(string group, int hours)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var effect = (JobRequirementLoadoutEffect) protos.Index<LoadoutEffectGroupPrototype>(group).Effects[0];

            bool Unlocks(double marine, double engineer) => effect.Requirement.Check(server.EntMan, protos, null,
                new Dictionary<string, TimeSpan>
                {
                    ["JobSecurityOfficer"] = TimeSpan.FromHours(marine),
                    ["JobTsfEngineer"] = TimeSpan.FromHours(engineer),
                }, out _);

            Assert.Multiple(() =>
            {
                Assert.That(Unlocks(0, hours - 1), Is.False);
                Assert.That(Unlocks(0, hours), Is.True, "Engineer hours must count.");
                Assert.That(Unlocks(hours, 0), Is.True, "Marine hours must still count.");
                Assert.That(Unlocks(hours / 2d, hours / 2d), Is.True, "Hours on both must add up.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
