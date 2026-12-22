#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.RoundEndNames;
using Content.Shared._WG.RoundEndNames;
using Content.Shared.GameTicking;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.RoundEndNames;

/// <summary>A player who hides their account name at round end is left out of what other players are sent.</summary>
[TestFixture]
[TestOf(typeof(WGRoundEndNameSystem))]
public sealed class WGRoundEndNameTest : GameTest
{
    [Test]
    public async Task HiddenNamesLeaveTheList()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var system = SEntMan.System<WGRoundEndNameSystem>();
        var user = ServerSession!.UserId;
        var name = ServerSession.Name;
        var full = new[]
        {
            new RoundEndMessageEvent.RoundEndPlayerInfo { PlayerOOCName = name, PlayerICName = "Ada Lovelace", PlayerGuid = user },
            new RoundEndMessageEvent.RoundEndPlayerInfo { PlayerOOCName = name, PlayerICName = name, PlayerGuid = user },
            new RoundEndMessageEvent.RoundEndPlayerInfo { PlayerOOCName = "someoneelse", PlayerICName = "Bob", PlayerGuid = new NetUserId(Guid.NewGuid()) },
        };

        await Server.WaitAssertion(() =>
            Assert.That(system.Public(full).Count(info => info.PlayerOOCName == name), Is.EqualTo(2), "names show by default."));

        await OverrideCVar(Side.Client, WGRoundEndNameCVars.HideName, true);
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var stand = Server.ResolveDependency<ILocalizationManager>().GetString("wg-round-end-name-hidden");
            var shown = system.Public(full);
            var kept = system.Public(full, keepIds: true);
            Assert.Multiple(() =>
            {
                Assert.That(shown, Has.Length.EqualTo(3));
                Assert.That(shown.Any(info => info.PlayerOOCName == name || info.PlayerICName == name || info.PlayerGuid == user), Is.False);
                Assert.That(shown.Count(info => info.PlayerOOCName == stand), Is.EqualTo(2));
                Assert.That(shown.Any(info => info.PlayerICName == "Ada Lovelace"), "the character still shows.");
                Assert.That(shown.Any(info => info.PlayerOOCName == "someoneelse"), "other names stay.");
                Assert.That(kept.Count(info => info.PlayerGuid == user && info.PlayerOOCName == stand), Is.EqualTo(2));
                Assert.That(system.Shown(user, name), Is.EqualTo(stand));
                Assert.That(full[0].PlayerOOCName, Is.EqualTo(name), "the admins' list must keep the name.");
            });
        });
    }
}
