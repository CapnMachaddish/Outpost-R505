#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Subtle;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatFormatting;

/// <summary>Emotes and subtles show the character's name in the colour it has in speech.</summary>
[TestFixture]
[TestOf(typeof(ChatUIController))]
public sealed class EmoteNameColorTest
{
    [Test]
    public async Task EmotesColourTheNameAsSpeechDoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var server = pair.Server;
        var controller = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        await pair.Client.WaitPost(() =>
        {
            pair.Client.ResolveDependency<IConfigurationManager>().SetCVar(CCVars.ChatEnableColorName, true);
            controller.History.Clear();
        });

        await server.WaitPost(() => server.System<MetaDataSystem>().SetEntityName(player.Body, "David Ortega"));
        await pair.RunTicksSync(10);
        await server.WaitPost(() =>
        {
            server.System<ChatSystem>().TrySendInGameICMessage(player.Body, "bows deeply", InGameICChatType.Emote, ChatTransmitRange.Normal);
            server.System<SubtleSystem>().TrySendSubtle(player.Body, "winks slowly");
        });
        await pair.RunTicksSync(20);

        await pair.Client.WaitAssertion(() =>
        {
            var name = $"[bolditalic][Name][color={controller.GetNameColor("David Ortega")}]David Ortega[/color][/Name][/bolditalic]";
            foreach (var (channel, text) in new[] { (ChatChannel.Emotes, "bows deeply"), (ChatChannel.Subtle, "winks slowly") })
            {
                var line = controller.History.Select(h => h.Msg).LastOrDefault(m => m.Channel == channel && m.WrappedMessage.Contains(text));
                Assert.That(line, Is.Not.Null, $"no {channel} line reached the client.");
                Assert.That(line!.WrappedMessage, Does.Contain($"{name} {text}"));
                Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(line.WrappedMessage));
            }
        });

        await pair.CleanReturnAsync();
    }
}
