using System.Collections.Generic;
using System.Threading.Tasks;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.NpcSquads;

/// <summary>The squads' lines: every kind the squad brain speaks has words, and every line takes what it is given.</summary>
[TestFixture]
public sealed class SquadVoiceTest
{
    private static readonly string[] Voices = { "common", "tsf", "pdv" };

    /// <summary>Kinds every squad must be able to say, whatever its voice, because the brain calls for them.</summary>
    private static readonly string[] Spoken =
    {
        "contact", "contact-player", "contact-marked", "more", "outnumbered", "lost", "orders-hold", "orders-assault", "orders-move",
        "orders-withdraw", "clear", "fallback", "kill", "taking-fire", "hit", "hit-reply", "man-down", "leader-down",
        "reloading", "covering", "moving", "flank-left", "flank-right", "arrived", "assault", "command", "empty",
        "friendly-fire", "idle", "idle-reply",
    };

    [Test]
    public async Task EveryLineHasItsWords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var args = new (string, object)[]
            {
                ("direction", "north"), ("count", 3), ("range", 25), ("ours", 4), ("up", 4), ("down", 1), ("left", 2), ("name", "Okafor"), ("wearing", "red hardsuit"), ("kills", 2),
            };
            var lines = 0;
            foreach (var kind in Spoken)
            {
                Assert.That(loc.HasString($"wg-squad-common-{kind}-1"), Is.True, $"No squad can say anything for '{kind}'.");
                foreach (var voice in Voices)
                {
                    for (var n = 1; loc.HasString($"wg-squad-{voice}-{kind}-{n}"); n++)
                    {
                        var said = loc.GetString($"wg-squad-{voice}-{kind}-{n}", args);
                        Assert.That(said, Does.Not.Contain("{").And.Not.Contain("$"), $"wg-squad-{voice}-{kind}-{n} is missing something: {said}");
                        Assert.That(said.Trim(), Is.Not.Empty);
                        lines++;
                    }
                }
            }

            // One and none read as words, not as figures.
            var one = loc.GetString("wg-squad-common-contact-9", ("direction", "north"), ("count", 1), ("range", 25));
            Assert.That(one, Does.Contain("Just the one"));
            var none = loc.GetString("wg-squad-common-kill-8", ("left", 0));
            Assert.That(none, Does.Contain("That's all I can see"));
            TestContext.Out.WriteLine($"{lines} squad lines");
            Assert.That(lines, Is.GreaterThan(250));
        });

        await pair.CleanReturnAsync();
    }
}
