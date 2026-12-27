#nullable enable
using System.Linq;
using Content.Client._WG.LoreBook;
using Content.Client._WG.MentorHelp;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>Report 2729: the pages offered for a question are about it, and are ones the guidebook opens.</summary>
[TestFixture]
[TestOf(typeof(MentorGuideLinks))]
public sealed class MentorGuideSuggestTest
{
    [Test]
    public async Task SuggestionsMatchWholeWords()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            string[] Ids(string question) => MentorGuideLinks.Suggest(question, prototypes, 100).Select(entry => entry.ID).ToArray();

            var emotes = Ids("How do i actually use new emotes? Like that ones what was added recently?");
            Assert.That(emotes, Does.Not.Contain("MonolithRuleRoleplaySevenSafeZones"), "\"ones\" is not \"zones\".");
            Assert.That(emotes, Does.Not.Contain("MMC"), "\"actually\" is not \"manufacturing\".");

            var surgery = Ids("How does surgery work");
            Assert.That(surgery, Does.Contain("Surgery"));
            Assert.That(surgery, Does.Not.Contain("PipeNetworks"), "\"work\" is not \"networks\".");

            var lore = client.EntMan.System<WGLoreBookSystem>();
            Assert.That(lore.IsLore("WGLoreThreats"));
            Assert.That(Ids("who is hunting me").Where(id => lore.IsLore(id)), Is.Empty, "the guidebook can't open a lore page.");
        });

        await pair.CleanReturnAsync();
    }
}
