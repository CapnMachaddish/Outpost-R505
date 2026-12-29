#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatInput;
using Content.Client.Gameplay;
using Content.Client.Ghost;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatInput;

/// <summary>Messages sent from the composer can be put back in it.</summary>
[TestFixture]
[TestOf(typeof(WGChatComposeWindow))]
public sealed class WGComposerSentTest
{
    [Test]
    public async Task SentMessagesComeBackToTheEditor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var chat = ui.GetUIController<ChatUIController>();
            var box = new ChatInputBox();
            ui.StateRoot.AddChild(box);
            box.ChannelSelector.Select(ChatSelectChannel.OOC);
            chat.WgComposerDraft = null;
            var before = chat.WgComposerSent.Count;

            const string post = "first line\nsecond line";
            var composer = Open(box);
            Assert.That(composer.SentButton.Disabled, Is.EqualTo(before == 0), "With nothing sent the list has nothing to show.");

            // One that doesn't go out isn't kept.
            composer.Send();
            Assert.That(composer.IsOpen, Is.True);
            Assert.That(chat.WgComposerSent, Has.Count.EqualTo(before));

            composer.Editor.TextRope = new Rope.Leaf(post);
            composer.Send();
            Assert.That(composer.IsOpen, Is.False, "The message wasn't sent.");
            Assert.That(chat.WgComposerSent, Has.Count.EqualTo(before + 1), "The sent message wasn't kept.");
            var ooc = ChannelSelectorButton.ChannelSelectorName(ChatSelectChannel.OOC);
            Assert.That(WGChatComposeWindow.SentLabel(chat.WgComposerSent[0]), Is.EqualTo($"{ooc}: first line"));

            // It comes back whole, under what is typed, and the picked channel stays.
            composer = Open(box);
            Assert.That(composer.SentButton.Disabled, Is.False);
            composer.PickChannel(ChatSelectChannel.LOOC);
            composer.PickSent(0);
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo(post));
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.LOOC), "Picking a message changed the channel.");
            composer.Editor.TextRope = new Rope.Leaf("typed");
            composer.PickSent(0);
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo($"typed\n{post}"), "Picking a message lost what was typed.");

            // An empty send's refusal goes once there is something to send again.
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Send();
            Assert.That(composer.Refusal, Is.Not.Empty, "An empty message wasn't refused.");
            composer.PickSent(-1);
            Assert.That(composer.Refusal, Is.Not.Empty, "Picking nothing cleared the refusal.");
            composer.PickSent(0);
            Assert.That(composer.Refusal, Is.Empty, "The refusal of the empty message is still shown.");
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();

            // Newest first, one sent again only once, and no more than the limit.
            for (var i = 0; i < ChatUIController.WgComposerSentMax + 5; i++)
            {
                chat.WgRememberComposed(new WGComposerSent($"message {i}", ooc));
            }

            chat.WgRememberComposed(new WGComposerSent("message 10", ooc));
            Assert.That(chat.WgComposerSent, Has.Count.EqualTo(ChatUIController.WgComposerSentMax));
            Assert.That(chat.WgComposerSent[0].Text, Is.EqualTo("message 10"));
            Assert.That(chat.WgComposerSent.Count(sent => sent.Text == "message 10"), Is.EqualTo(1));

            // The list's button leaves room for a subtle emote's target list and Refresh, even in the smallest window.
            composer = new WGChatComposeWindow(box, subtle: true);
            composer.SetSize = composer.MinSize;
            composer.OpenCentered();
            composer.Measure(composer.MinSize);
            composer.Arrange(UIBox2.FromDimensions(Vector2.Zero, composer.MinSize));
            var toolbar = composer.SentButton.Parent!;
            var refresh = toolbar.Children.Last();
            var shown = refresh.DesiredSize.X;
            refresh.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
            Assert.That(shown, Is.EqualTo(refresh.DesiredSize.X), "The toolbar has no room for its last button.");
            Assert.That(composer.ReachPicker.Width, Is.GreaterThanOrEqualTo(composer.ReachPicker.MinWidth), "The target list is squeezed.");
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();

            box.Orphan();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Local sent by a ghost, from a composer opened while alive, is listed as the dead chat it went to.</summary>
    [Test]
    public async Task GhostLocalIsListedAsDead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var ghosts = client.System<GhostSystem>();

        // Local is only offered in the game, and the dummy ticker leaves the client out of it.
        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await Become("MobHuman");
        await WaitFor(() => !ghosts.IsGhost && (chat.CanSendChannels & ChatSelectChannel.Local) != 0, "speak as a living body");

        ChatInputBox box = default!;
        WGChatComposeWindow composer = default!;
        await client.WaitAssertion(() =>
        {
            box = new ChatInputBox();
            client.ResolveDependency<IUserInterfaceManager>().StateRoot.AddChild(box);
            chat.WgComposerDraft = null;
            composer = Open(box);
            composer.PickChannel(ChatSelectChannel.Local);
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.Local), "The living can't pick Local.");
        });

        await Become("MobObserver");
        await WaitFor(() => ghosts.IsGhost && (chat.CanSendChannels & ChatSelectChannel.Dead) != 0, "speak as a ghost");

        await client.WaitAssertion(() =>
        {
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.Local), "The open composer changed its channel.");
            composer.Editor.TextRope = new Rope.Leaf("from beyond");
            composer.Send();
            Assert.That(composer.IsOpen, Is.False, $"The message wasn't sent: {composer.Refusal}");
            Assert.That(chat.WgComposerSent[0],
                Is.EqualTo(new WGComposerSent("from beyond", ChannelSelectorButton.ChannelSelectorName(ChatSelectChannel.Dead))),
                "The message isn't listed under dead chat.");
            box.Orphan();
        });

        await WaitFor(() => chat.History.Any(entry => entry.Msg.Channel == ChatChannel.Dead && entry.Msg.Message.Contains("beyond")),
            "see its message in dead chat");

        await pair.CleanReturnAsync();
        return;

        async Task Become(string prototype)
        {
            // The server takes no chat from a body without a mind.
            await server.WaitPost(() =>
            {
                var minds = server.System<SharedMindSystem>();
                minds.WipeMind(pair.Player!.ContentData()?.Mind);
                minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, server.EntMan.SpawnAttachedTo(prototype, map.GridCoords));
            });
        }

        async Task WaitFor(Func<bool> condition, string what)
        {
            for (var tick = 0; tick < 300 && !condition(); tick++)
                await pair.RunTicksSync(1);
            Assert.That(condition(), Is.True, $"The client could never {what}; it can send on {chat.CanSendChannels}.");
        }
    }

    private static WGChatComposeWindow Open(ChatInputBox box)
    {
        var composer = new WGChatComposeWindow(box);
        composer.OpenCentered();
        return composer;
    }
}
