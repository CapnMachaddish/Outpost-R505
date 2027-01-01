#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server.Pointing.EntitySystems;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Pointing;

/// <summary>Pointing at something is written to the emotes channel, and pointing at it again at once isn't.</summary>
[TestFixture]
[TestOf(typeof(PointingSystem))]
public sealed class PointingChatTest
{
    [Test]
    public async Task PointingIsWrittenToChatOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var server = pair.Server;
        var pointing = server.System<PointingSystem>();
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        await pair.Client.WaitPost(() => chat.History.Clear());

        var crowbar = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            crowbar = server.EntMan.SpawnAttachedTo("Crowbar", player.Map.GridCoords);
            Assert.That(pointing.TryPoint(player.Session, player.Map.GridCoords, crowbar), Is.True);
        });
        await pair.RunTicksSync(120);
        await server.WaitAssertion(() =>
            Assert.That(pointing.TryPoint(player.Session, player.Map.GridCoords, crowbar), Is.True, "the second point still points."));
        await pair.RunTicksSync(15);

        await pair.Client.WaitAssertion(() =>
        {
            var lines = chat.History.Select(h => h.Msg)
                .Where(m => m.Channel == ChatChannel.Emotes && m.Message.StartsWith("You point at")).ToList();
            Assert.That(lines, Has.Count.EqualTo(1), "the line should be written once.");
            Assert.That(lines[0].SenderEntity, Is.EqualTo(NetEntity.Invalid), "a source would put a speech bubble over the popup.");
        });

        await pair.CleanReturnAsync();
    }
}
