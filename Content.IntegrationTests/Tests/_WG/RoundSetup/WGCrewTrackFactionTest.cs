using System.Reflection;
using Content.Server._WG.RoundSetup;
using Content.Shared._Mono.Company;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

/// <summary>
/// Faction-wide tracking (#1302): members of one regular faction may track each other; Vagrants, TSFMC contractors
/// and civilians, and the Underground may not, even where their company shares a faction's prefix.
/// </summary>
[TestFixture]
[TestOf(typeof(WGRoundSetupSystem))]
public sealed class WGCrewTrackFactionTest
{
    [TestCase("TSF", "TSFHighComm", true)]
    [TestCase("TSF", "TSFCivilian", false)]
    [TestCase("TSFCivilian", "TSFCivilian", false)]
    [TestCase("PDV", "PDVCivilian", false)]
    [TestCase("Colonial", "Colonial", true)]
    [TestCase("USSP", "TSF", false)]
    [TestCase("Underground", "Underground", false)]
    [TestCase("None", "None", false)]
    public async Task FactionTrackingFollowsTheRules(string tracker, string target, bool allowed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var canTrack = typeof(WGRoundSetupSystem).GetMethod("CanTrack", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await server.WaitAssertion(() =>
        {
            var first = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var second = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.EnsureComponent<CompanyComponent>(first).CompanyName = tracker;
            entMan.EnsureComponent<CompanyComponent>(second).CompanyName = target;

            var result = (bool) canTrack.Invoke(entMan.System<WGRoundSetupSystem>(), new object[] { first, second })!;
            Assert.That(result, Is.EqualTo(allowed), $"{tracker} tracking {target}");
        });

        await pair.CleanReturnAsync();
    }
}
