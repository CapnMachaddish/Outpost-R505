#nullable enable
using Content.Client._WG.ChatInput;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.ChatLimits;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._WG.ChatInput;

/// <summary>The growing chat input, its counter, the composer and the help popup.</summary>
[TestFixture]
[TestOf(typeof(WGChatInputEdit))]
public sealed class WGChatInputTest
{
    [Test]
    public void NewLinesStayOnlyWhereMessagesSpanThem()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ChatUIController.WgFoldNewlines(ChatSelectChannel.Local, "one\r\ntwo"), Is.EqualTo("one two"));
            Assert.That(ChatUIController.WgFoldNewlines(ChatSelectChannel.Radio, "one\ntwo"), Is.EqualTo("one two"));
            Assert.That(ChatUIController.WgFoldNewlines(ChatSelectChannel.Emotes, "one\r\ntwo"), Is.EqualTo("one\ntwo"));
            Assert.That(ChatUIController.WgFoldNewlines(ChatSelectChannel.LOOC, "one\ntwo"), Is.EqualTo("one\ntwo"));
        });
    }

    [Test]
    public async Task InputCounterComposerAndHelp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var limit = client.CfgMan.GetCVar(WGChatLimitCVars.IcMaxMessageLength);

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var box = new ChatInputBox();
            ui.StateRoot.AddChild(box);
            box.ChannelSelector.Select(ChatSelectChannel.Local);

            // Text round-trips, and sending raises the entered event with it.
            string? entered = null;
            box.Input.OnTextEntered += args => entered = args.Text;
            box.Input.SetText("hello there");
            Assert.That(box.Input.Text, Is.EqualTo("hello there"));
            box.Input.ForceSubmitText();
            Assert.That(entered, Is.EqualTo("hello there"));

            // The counter shows past half the limit, with what's left.
            var counter = FindLabel(box, "WGChatCounter");
            box.Input.SetText(new string('a', limit / 4));
            Assert.That(counter.Visible, Is.False, "The counter showed for a short message.");
            box.Input.SetText(new string('a', limit - 10));
            Assert.That(counter.Visible, Is.True, "The counter didn't show near the limit.");
            Assert.That(counter.Text, Is.EqualTo("10"));
            Assert.That(box.WgRemaining(new string('a', limit + 5)), Is.EqualTo(-5));

            // The composer starts from the draft and leaves it in the input when closed without sending.
            box.Input.SetText("a draft");
            var composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            composer.Close();
            Assert.That(box.Input.Text, Is.EqualTo("a draft"), "Closing the composer lost the draft.");

            // A formatting button wraps the selection, and the preview shows the emphasis as the chat log will.
            box.ChannelSelector.Select(ChatSelectChannel.Local);
            box.Input.SetText("a quiet word");
            composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            composer.Editor.CursorPosition = new TextEdit.CursorPos(7, TextEdit.LineBreakBias.Top);
            composer.Editor.SelectionStart = new TextEdit.CursorPos(2, TextEdit.LineBreakBias.Top);
            composer.Format(WGChatFormatEdit.Italic);
            Assert.That(composer.PreviewMarkup, Does.Contain("[italic]quiet[/italic]"), "The preview didn't show the emphasis.");
            Assert.That(composer.Editor.SelectionLength, Is.EqualTo(5), "The formatted words weren't left selected.");
            composer.Close();
            Assert.That(box.Input.Text, Is.EqualTo("a |quiet| word"), "The formatting button didn't wrap the selection.");

            // The row's buttons all sit at the bottom, where they stay while the input grows.
            foreach (var name in new[] { "ChannelSelector", "WGChatCompose", "WGChatHelp", "FilterButton" })
            {
                Assert.That(FindControl(box, name).VerticalAlignment, Is.EqualTo(Control.VAlignment.Bottom), $"{name} isn't aligned with the others.");
            }

            // Channels that keep new lines and take emphasis are the ones the preview treats that way.
            Assert.That(WGChatPreview.TakesEmphasis(ChatSelectChannel.Subtle), Is.True);
            Assert.That(WGChatPreview.TakesEmphasis(ChatSelectChannel.LOOC), Is.False);
            Assert.That(WGChatPreview.KeepsNewlines(ChatSelectChannel.Subtle), Is.True);
            Assert.That(WGChatPreview.KeepsNewlines(ChatSelectChannel.Local), Is.False);

            // The help builds from Fluent and its markup parses.
            Assert.DoesNotThrow(() => _ = new WGChatHelpPopup());

            ui.StateRoot.RemoveChild(box);
        });

        await pair.CleanReturnAsync();
    }

    private static Label FindLabel(Control root, string name)
    {
        return TryFind(root, name) ?? throw new AssertionException($"No label named {name}.");
    }

    private static Control FindControl(Control root, string name)
    {
        return TryFindControl(root, name) ?? throw new AssertionException($"No control named {name}.");
    }

    private static Control? TryFindControl(Control root, string name)
    {
        foreach (var child in root.Children)
        {
            if (child.Name == name)
                return child;

            if (TryFindControl(child, name) is { } found)
                return found;
        }

        return null;
    }

    private static Label? TryFind(Control root, string name)
    {
        foreach (var child in root.Children)
        {
            if (child is Label label && child.Name == name)
                return label;

            if (TryFind(child, name) is { } found)
                return found;
        }

        return null;
    }
}
