#nullable enable
using System.Text.RegularExpressions;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Map data reports from the 2026-12-09 feedback export (world group).</summary>
[TestFixture]
public sealed class WGFeedbackBatch1209WorldTest
{
    /// <summary>The block of a map entity: its "- uid:" line up to the next entity or prototype header.</summary>
    private static string EntityBlock(string map, string uid)
    {
        var match = Regex.Match(map, @"^  - uid: " + uid + @"\r?\n(?:(?!  - uid: |- proto: ).*\r?\n?)*", RegexOptions.Multiline);
        Assert.That(match.Success, Is.True, $"entity {uid} not found");
        return match.Value;
    }

    /// <summary>#1874: Anvilhold's air mixer and distro pump start on, mixing air rather than 50/50.</summary>
    [Test]
    public async Task AnvilholdAirSupplyStartsOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            var map = resources.ContentFileReadText(new ResPath("/Maps/_WG/Drydock/drydock.yml")).ReadToEnd();
            var mixer = EntityBlock(map, "638");
            Assert.That(mixer, Does.Contain("enabled: True"));
            Assert.That(mixer, Does.Contain("inletOneConcentration: 0.22"));
            Assert.That(EntityBlock(map, "743"), Does.Contain("enabled: True"));
        });

        await pair.CleanReturnAsync();
    }
}
