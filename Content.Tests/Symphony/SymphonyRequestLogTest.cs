using System.Threading.Tasks;
using Content.Server.Symphony;
using NUnit.Framework;

namespace Content.Tests.Symphony;

[TestFixture]
public sealed class SymphonyRequestLogTest
{
    /// <summary>A repeated request runs once, and an id that comes back with other contents never gets the old answer.</summary>
    [Test]
    public async Task RunsOnceAndRefusesChangedContents()
    {
        var log = new SymphonyRequestLog<string>();
        var runs = 0;
        Task<string> Send(string id, string contents) =>
            log.Once(id, contents, () => Task.FromResult($"paid {++runs}"), () => "changed");

        Assert.That(await Send("a", "300"), Is.EqualTo("paid 1"));
        Assert.That(await Send("a", "300"), Is.EqualTo("paid 1"));
        Assert.That(await Send("a", "500"), Is.EqualTo("changed"));
        Assert.That(await Send("a", "300"), Is.EqualTo("paid 1"), "The refusal doesn't replace the first answer.");
        Assert.That(await Send("b", "500"), Is.EqualTo("paid 2"));
    }
}