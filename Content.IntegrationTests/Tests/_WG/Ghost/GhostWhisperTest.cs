#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Ghost;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>Report 2744: whoever hears everything, as a ghost does, hears a whisper in full a few metres off.</summary>
[TestFixture]
[TestOf(typeof(ChatSystem))]
public sealed class GhostWhisperTest
{
    private const string Heard = "the copper kettle sits beside the marble staircase";
    private const string Muffled = "a velvet curtain hangs behind the frozen harbour";

    [Test]
    public async Task HearsWhispersInFull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        EntityUid speaker = default;
        await server.WaitPost(() =>
        {
            // Past where a whisper is clear, 2 m, and short of where it ends, 5 m.
            speaker = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, player.Map.GridCoords.Offset(new Vector2(3.5f, 0f)));
        });
        await pair.RunTicksSync(5);

        Assert.That(await Hears(Muffled), Is.False, "somebody alive catches only fragments from there.");

        await server.WaitPost(() => entMan.EnsureComponent<GhostHearingComponent>(player.Body));
        Assert.That(await Hears(Heard), Is.True, "a ghost that hears everything got fragments.");

        await pair.CleanReturnAsync();
        return;

        async Task<bool> Hears(string text)
        {
            var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            await server.WaitPost(() =>
                entMan.System<ChatSystem>().TrySendInGameICMessage(speaker, text, InGameICChatType.Whisper, ChatTransmitRange.Normal));
            await pair.RunTicksSync(30);
            return chat.History.Any(entry => entry.Msg.WrappedMessage.Contains(text, StringComparison.OrdinalIgnoreCase));
        }
    }
}
