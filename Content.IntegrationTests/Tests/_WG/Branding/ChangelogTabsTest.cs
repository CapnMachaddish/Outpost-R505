#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Changelog;

namespace Content.IntegrationTests.Tests._WG.Branding;

/// <summary>Which changelogs the client loads: each one is a tab, and the first sets the unread marker.</summary>
[TestFixture]
[TestOf(typeof(ChangelogManager))]
public sealed class ChangelogTabsTest
{
    [Test]
    public async Task MonolithHasNoTab()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var manager = pair.Client.ResolveDependency<ChangelogManager>();
        List<ChangelogManager.Changelog> changelogs = await manager.LoadChangelog();
        var names = changelogs.Select(changelog => changelog.Name).ToList();

        Assert.That(names, Does.Not.Contain("Monolith"));
        Assert.That(names, Does.Contain(ChangelogManager.MainChangelogName));
        Assert.That(names[0], Is.EqualTo("Wolfgate"), "The unread marker follows the first changelog.");
        await pair.CleanReturnAsync();
    }
}
