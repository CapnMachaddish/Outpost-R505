#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatFormatting;
using Content.Client._WG.ChatInput;
using Content.Client._WG.Feedback;
using Content.Client._WG.Subtle;
using Content.Shared.Radio;
using Robust.Shared.GameObjects;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.ChatLimits;
using Content.Shared._WG.Subtle;
using Content.Shared.Chat;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatInput;

/// <summary>The growing chat input, the count in its channel selector, the composer, refused messages and the help popup.</summary>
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

    /// <summary>A box squeezed below one character, as beside the shields in a small cockpit, still lays out its text.</summary>
    [Test]
    public async Task ASqueezedBoxKeepsRoomForItsText()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var input = new WGChatInputEdit();
            pair.Client.ResolveDependency<IUserInterfaceManager>().StateRoot.AddChild(input);
            input.SetText("Talk\u2026");
            var room = new Vector2(9, 30);
            input.Measure(room);
            Assert.DoesNotThrow(() => input.Arrange(UIBox2.FromDimensions(Vector2.Zero, room)));
            Assert.That(input.Edit.Width, Is.GreaterThanOrEqualTo(WGChatInputEdit.MinTextWidth));
            input.Orphan();

            // A narrow row drops the buttons it can do without, and shows them again once there is room.
            var box = new ChatInputBox();
            pair.Client.ResolveDependency<IUserInterfaceManager>().StateRoot.AddChild(box);
            foreach (var (width, shown) in new[] { (400, true), (184, false), (400, true) })
            {
                box.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, 40)));
                Assert.That(box.WgComposeButton.Visible, Is.EqualTo(shown), $"The composer button at {width}");
                Assert.That(box.WgHelpButton.Visible, Is.EqualTo(shown), $"The help button at {width}");
                Assert.That(box.FilterButton.Visible, Is.True);
            }
            box.Orphan();
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InputCounterComposerRefusalsAndHelp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var limit = client.CfgMan.GetCVar(WGChatLimitCVars.IcMaxMessageLength);

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var chat = ui.GetUIController<ChatUIController>();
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

            // The channel selector counts the characters left from the first one, and shows the count in place of the
            // channel's name only below a fifth of the limit.
            var selector = box.ChannelSelector;
            var local = ChannelSelectorButton.ChannelSelectorName(ChatSelectChannel.Local);
            box.Input.Clear();
            Assert.That(selector.WgRemaining, Is.Null);
            Assert.That(selector.Text, Is.EqualTo(local), "An empty box should show the channel's name.");
            box.Input.SetText("hi");
            Assert.That(selector.WgRemaining, Is.EqualTo(limit - 2), "The selector didn't count from the first character.");
            Assert.That(selector.WgLimit, Is.EqualTo(limit));
            Assert.That(selector.Text, Is.EqualTo(local), "With room to spare the selector should keep the channel's name.");
            box.Input.SetText(new string('a', limit - 10));
            Assert.That(selector.WgRemaining, Is.EqualTo(10));
            Assert.That(selector.Text, Is.EqualTo("10"));
            Assert.That(selector.Modulate, Is.EqualTo(StyleNano.ConcerningOrangeFore), "The count didn't warn near the limit.");
            box.Input.SetText(new string('a', limit + 5));
            Assert.That(selector.Text, Is.EqualTo("-5"));
            Assert.That(selector.Modulate, Is.EqualTo(StyleNano.DangerousRedFore), "The count didn't turn red past the limit.");
            Assert.That(box.WgRemaining(new string('a', limit + 5)), Is.EqualTo(-5));
            box.Input.Clear();
            Assert.That(selector.Text, Is.EqualTo(local), "The channel's name didn't come back.");
            Assert.That(TryFind(box, "WGChatCounter"), Is.Null, "The separate counter label is gone.");

            // An empty box is one line with no scroll bar, whatever its placeholder does.
            Assert.That(box.Input.ShownLines, Is.LessThanOrEqualTo(1));
            Assert.That(box.Input.ScrollBarShown, Is.False);

            // The ✎, emoji, ? and filter buttons are one strip with no gaps.
            var strip = box.WgButtons;
            Assert.That(strip.SeparationOverride, Is.Zero);
            Assert.That(strip.Children.Select(c => c.Name), Is.EqualTo(new[] { "WGChatCompose", "WGChatEmoji", "WGChatHelp", "FilterButton" }));
            foreach (var button in strip.Children)
            {
                Assert.That(button.ToolTip, Is.Not.Null.And.Not.Empty, $"{button.Name} doesn't say what it does.");
            }

            // The ✎ button is held down while a composer is open, and pressing it again closes the composer.
            Assert.That(box.WgComposeButton.Pressed, Is.False);
            box.WgToggleComposer();
            Assert.That(box.WgComposer, Is.Not.Null, "The ✎ button didn't open the composer.");
            Assert.That(box.WgComposeButton.Pressed, Is.True);
            box.WgToggleComposer();
            Assert.That(box.WgComposer, Is.Null, "Pressing ✎ again didn't close the composer.");
            Assert.That(box.WgComposeButton.Pressed, Is.False);
            box.WgOpenComposer();
            Assert.That(box.WgComposeButton.Pressed, Is.True);
            box.WgComposer!.Close();
            Assert.That(box.WgComposeButton.Pressed, Is.False, "The ✎ button stayed down after the window was closed.");

            // A refused message flashes the box.
            Assert.That(box.WgFlashing, Is.False);
            box.WgFlashRefused();
            Assert.That(box.WgFlashing, Is.True);

            // With no draft of its own the composer takes the chat box's. Closed without sending, it keeps the draft
            // itself: the chat box stays empty, and the next composer starts from it.
            chat.WgComposerDraft = null;
            box.Input.SetText("a draft");
            var composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            Assert.That(box.Input.Text, Is.Empty, "The composer should take the draft.");
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.Local), "The composer starts on the chat box's channel.");
            composer.Close();
            Assert.That(box.Input.Text, Is.Empty, "Closing the composer put its draft back in the chat box.");
            Assert.That(chat.WgComposerDraft?.Text, Is.EqualTo("a draft"), "Closing the composer lost the draft.");

            // It picks its own channel, and its draft comes back on it. The chat box's text and channel are left alone.
            composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo("a draft"), "The composer didn't start from its draft.");
            Assert.That(chat.WgComposerDraft, Is.Null, "A draft taken back into the composer should leave the store.");
            composer.PickChannel(ChatSelectChannel.OOC);
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.OOC));
            Assert.That(box.ChannelSelector.SelectedChannel, Is.EqualTo(ChatSelectChannel.Local), "The composer's channel is its own.");
            composer.Close();
            Assert.That(box.ChannelSelector.SelectedChannel, Is.EqualTo(ChatSelectChannel.Local), "Closing the composer changed the chat box's channel.");

            box.Input.SetText("typed in the box");
            composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo("a draft"));
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.OOC), "The draft came back without its channel.");
            Assert.That(box.Input.Text, Is.EqualTo("typed in the box"), "The composer took the chat box's text over its own draft.");
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();
            Assert.That(chat.WgComposerDraft, Is.Null, "An empty composer left a draft.");

            // Nothing to send: the composer stays open, says why and flashes.
            box.Input.Clear();
            composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            composer.Send();
            Assert.That(composer.IsOpen, Is.True, "A message that wasn't sent closed the composer.");
            Assert.That(composer.Refusal, Is.Not.Empty);
            Assert.That(composer.Flashing, Is.True);

            // Picking Subtle swaps the channel list for the target list: a Subtle, then the two AGS ranges.
            composer.PickChannel(ChatSelectChannel.Subtle);
            Assert.That(composer.Subtle, Is.True);
            Assert.That(composer.Reach.Ags, Is.False, "A subtle emote starts as a Subtle.");
            Assert.That(composer.Reaches.Count, Is.GreaterThanOrEqualTo(3));
            composer.PickReach(2);
            Assert.That(composer.Reach.Ags, Is.True);
            Assert.That(composer.Reach.Reach, Is.EqualTo(WGAgsReach.SameTile));
            Assert.That(composer.Reach.CommandWord, Is.EqualTo(WGSubtleTargets.SameTileWord));

            // A subtle draft is kept aside, never in the chat box, and the next subtle composer starts from it.
            composer.Editor.TextRope = new Rope.Leaf("a quiet nod");
            composer.Close();
            Assert.That(box.Input.Text, Is.Empty, "A subtle draft ended up in the chat box.");
            Assert.That(chat.WgSubtleDraft, Is.EqualTo("a quiet nod"));
            box.WgOpenComposer(subtle: true);
            Assert.That(box.WgComposer, Is.Not.Null);
            composer = box.WgComposer!;
            Assert.That(composer.Subtle, Is.True);
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo("a quiet nod"));
            Assert.That(chat.WgSubtleDraft, Is.Empty);
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();
            Assert.That(box.WgComposer, Is.Null);

            // The people in view have their own part of the target list, which says so when there is nobody.
            var subtleTargets = client.System<WGSubtleClientSystem>();
            subtleTargets.SetTargets(new List<WGSubtleTarget>());
            composer = new WGChatComposeWindow(box, subtle: true);
            composer.OpenCentered();
            var targets = composer.ReachPicker;
            Assert.That(composer.Reaches.Count, Is.EqualTo(WGSubtleChoice.Ranges));
            Assert.That(targets.ItemCount, Is.EqualTo(WGSubtleChoice.Ranges + 3), "Expected the ranges, a heading, a line for nobody and the way back.");
            Assert.That(targets.IsItemDisabled(WGSubtleChoice.Ranges), Is.True, "The heading can't be picked.");
            Assert.That(targets.IsItemDisabled(WGSubtleChoice.Ranges + 1), Is.True, "The line for nobody can't be picked.");

            subtleTargets.SetTargets(new List<WGSubtleTarget> { new(new NetEntity(424242), "Ada"), new(new NetEntity(424243), "Ada (2)") });
            Assert.That(composer.Reaches.Count, Is.EqualTo(WGSubtleChoice.Ranges + 2), "The people in view didn't reach the list.");
            Assert.That(targets.ItemCount, Is.EqualTo(WGSubtleChoice.Ranges + 4));
            Assert.That(targets.IsItemDisabled(WGSubtleChoice.Ranges), Is.True);
            Assert.That(targets.IsItemDisabled(WGSubtleChoice.Ranges + 1), Is.False, "A person in view can't be picked.");
            composer.PickReach(WGSubtleChoice.Ranges);
            Assert.That(composer.Reach.Reach, Is.EqualTo(WGAgsReach.Person));
            Assert.That(composer.Reach.Name, Is.EqualTo("Ada"));
            Assert.That(composer.Reach.CommandWord, Is.EqualTo("424242"));

            // Someone picked stays picked after walking out of view; the server has the last word when it is sent.
            subtleTargets.SetTargets(new List<WGSubtleTarget>());
            Assert.That(composer.Reach.Name, Is.EqualTo("Ada"));
            Assert.That(composer.Reaches.Count, Is.EqualTo(WGSubtleChoice.Ranges + 1));
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();

            // The AGS key opens it on an AGS for the tiles around, even after a Subtle, and keeps an AGS already picked.
            chat.WgLastSubtleChoice = WGSubtleChoice.Subtle;
            box.WgOpenComposer(ags: true);
            composer = box.WgComposer!;
            Assert.That(composer.Subtle, Is.True);
            Assert.That(composer.Reach.Ags, Is.True, "The AGS key opened a Subtle.");
            Assert.That(composer.Reach.Reach, Is.EqualTo(WGAgsReach.Near));
            composer.PickReach(2);
            composer.PickAgs();
            Assert.That(composer.Reach.Reach, Is.EqualTo(WGAgsReach.SameTile), "The AGS key changed an AGS already picked.");
            composer.Close();

            // The composer lists the player's radio channels under Radio, in the channel selector's order, starts on
            // the chat box's, and a draft sent on one comes back set to it.
            var engineering = client.ProtoMan.Index<RadioChannelPrototype>("Engineering");
            var medical = client.ProtoMan.Index<RadioChannelPrototype>("Medical");
            chat.WgRadioChannelsOverride = new List<RadioChannelPrototype> { medical, engineering };
            try
            {
                box.ChannelSelector.WgSelectRadio(engineering);
                composer = new WGChatComposeWindow(box);
                composer.OpenCentered();
                Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.Radio));
                Assert.That(composer.PickedRadio, Is.EqualTo(engineering), "The composer didn't start on the chat box's radio channel.");
                Assert.That(composer.Channels.Select(e => (e.Channel, e.Radio)),
                    Is.EqualTo(WGChatChannelOrder.Build(chat.SelectableChannels | ChatSelectChannel.Radio, new[] { "Engineering", "Medical" })
                        .Select(e => (e.Channel, e.Radio))),
                    "The composer's list isn't in the channel selector's order.");
                composer.PickRadio("Medical");
                Assert.That(composer.PickedRadio, Is.EqualTo(medical));
                composer.PickChannel(ChatSelectChannel.Radio);
                Assert.That(composer.PickedRadio, Is.Null, "Radio itself is the headset's main channel.");
                composer.Close();

                composer = new WGChatComposeWindow(box, draft: new WGComposeDraft(ChatSelectChannel.Radio, null, "Medical"));
                composer.OpenCentered();
                Assert.That(composer.PickedRadio, Is.EqualTo(medical), "A draft didn't come back on its radio channel.");
                composer.Close();

                Assert.That(ChannelSelectorButton.WgRadioPrefix(medical), Is.EqualTo($":{medical.KeyCode} "));
                Assert.That(ChannelSelectorButton.WgRadioPrefix(null), Is.EqualTo(";"));
            }
            finally
            {
                chat.WgRadioChannelsOverride = null;
                box.ChannelSelector.Select(ChatSelectChannel.Local);
                box.Input.Clear();
            }

            // A message the server refuses comes back to the composer it was sent from, which flashes.
            box.ChannelSelector.Select(ChatSelectChannel.OOC);
            Assert.That(chat.WgSendComposed(box, "kept by the composer", ChatSelectChannel.OOC, null, out _), Is.True);
            chat.WgOnRefused();
            Assert.That(box.WgComposer, Is.Not.Null, "The refused message didn't reopen the composer.");
            composer = box.WgComposer!;
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo("kept by the composer"));
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.OOC));
            Assert.That(composer.Flashing, Is.True);
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();

            // A refusal with nothing sent just before it changes nothing.
            chat.WgOnRefused();
            Assert.That(box.WgComposer, Is.Null);
            Assert.That(box.Input.Text, Is.Empty);

            // One sent from a chat box goes back into that box.
            var chatBox = new ChatBox { SetSize = new Vector2(400, 300) };
            ui.WindowRoot.AddChild(chatBox);
            try
            {
                chatBox.ChatInput.ChannelSelector.Select(ChatSelectChannel.OOC);
                chatBox.ChatInput.Input.SetText("kept by the box");
                chat.SendMessage(chatBox, ChatSelectChannel.OOC);
                Assert.That(chatBox.ChatInput.Input.Text, Is.Empty, "A message that was sent should leave the box.");
                chat.WgOnRefused();
                Assert.That(chatBox.ChatInput.Input.Text, Is.EqualTo("kept by the box"), "The refused message didn't come back.");
                Assert.That(chatBox.ChatInput.WgFlashing, Is.True);

                // Over the limit: nothing is sent, the text stays and the box flashes.
                var tooLong = new string('a', WGChatLimits.MaxFor(client.CfgMan, ChatSelectChannel.OOC) + 1);
                chatBox.ChatInput.Input.SetText(tooLong);
                chat.SendMessage(chatBox, ChatSelectChannel.OOC);
                Assert.That(chatBox.ChatInput.Input.Text, Is.EqualTo(tooLong), "An over-long message left the box.");
            }
            finally
            {
                chatBox.Orphan();
                chat.UnregisterChat(chatBox);
            }

            box.ChannelSelector.Select(ChatSelectChannel.Local);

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
            Assert.That(chat.WgComposerDraft?.Text, Is.EqualTo("a |quiet| word"), "The formatting button didn't wrap the selection.");
            chat.WgComposerDraft = null;

            // A style button wraps the selection in its tag, the preview shows the style and not the tag, and a second press takes it off.
            box.Input.SetText("a quiet word");
            composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            composer.Editor.CursorPosition = new TextEdit.CursorPos(7, TextEdit.LineBreakBias.Top);
            composer.Editor.SelectionStart = new TextEdit.CursorPos(2, TextEdit.LineBreakBias.Top);
            // The buttons are icons in one row with the channel list, so each needs a tooltip to name it.
            Assert.That(composer.FormatButtons, Has.Count.EqualTo(6));
            foreach (var button in composer.FormatButtons)
            {
                Assert.That(button.Parent, Is.SameAs(composer.ReachPicker.Parent), "A formatting button is on another row.");
                Assert.That(button.ToolTip, Is.Not.Null.And.Not.Empty);
                Assert.That(button.Disabled, Is.False, "Local takes formatting.");
            }

            composer.ToggleStyle("color", "#ff0000");
            Assert.That(composer.PreviewMarkup, Does.Contain("[wgstyle="), "The preview didn't show the colour.");
            Assert.That(composer.PreviewMarkup, Does.Not.Contain("[color=#ff0000]"), "The preview shows the tag.");
            Assert.That(composer.Editor.SelectionLength, Is.EqualTo(5), "The coloured words weren't left selected.");
            composer.ToggleStyle("wave");
            composer.ToggleStyle("color", "#ff0000");
            composer.Close();
            Assert.That(chat.WgComposerDraft?.Text, Is.EqualTo("a [wave]quiet[/wave] word"), "The second press didn't take the colour off.");
            chat.WgComposerDraft = null;

            // The preview stops letters past the server's motion limit, as the sent message will.
            var moving = client.CfgMan.GetCVar(WGChatStyleCVars.MotionLetters);
            box.Input.SetText($"[shake]{new string('a', moving + 1)}[/shake]");
            composer = new WGChatComposeWindow(box);
            composer.OpenCentered();
            var runs = FormattedMessage.FromMarkupOrThrow(composer.PreviewMarkup).Nodes
                .First(node => node.Name == WGChatStyleWire.TagName && !node.Closing).Value.StringValue!;
            Assert.That(WGChatStyleWire.Decode(runs).Count(style => style.Moves), Is.EqualTo(moving));
            composer.Close();
            chat.WgComposerDraft = null;

            // The pickers take as many colours as their tag does, and open without a palette saved.
            var picker = new WGStylePickerWindow("test", 2, WGChatStyle.MaxGradientColors);
            picker.SetColors(new[] { 0xFF0000 });
            Assert.That(picker.Stops.Colors, Is.EqualTo(new[] { 0xFF0000, 0xFF0000 }), "A gradient needs two colours.");
            picker.Stops.Choose(0x0000FF);
            Assert.That(picker.Stops.Colors, Is.EqualTo(new[] { 0x0000FF, 0xFF0000 }));
            picker.Close();

            // The row's buttons all sit at the bottom, where they stay while the input grows.
            foreach (var name in new[] { "ChannelSelector", "WGChatCompose", "WGChatEmoji", "WGChatHelp", "FilterButton" })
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

    /// <summary>
    /// Ctrl+Backspace deletes the word before the caret at the end of a multi-line box, as elsewhere in the text, and the
    /// box says its text changed. Checked through the real keys on the bug report window's description.
    /// </summary>
    [Test]
    public async Task CtrlBackspaceWorksInEveryMultilineBox()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var input = client.ResolveDependency<IInputManager>();
            var window = new FeedbackWindow();
            window.OpenCentered();
            var edit = window.FindControl<TextEdit>("DescriptionEdit");
            var steps = window.FindControl<TextEdit>("StepsEdit");
            var heard = new List<string>();
            edit.OnTextChanged += args => heard.Add(Rope.Collapse(args.TextRope));

            void Press(TextEdit box)
            {
                box.GrabKeyboardFocus();
                input.KeyDown(new KeyEventArgs(Keyboard.Key.Control, false, false, true, false, false, 0));
                input.KeyDown(new KeyEventArgs(Keyboard.Key.BackSpace, false, false, true, false, false, 0));
                input.KeyUp(new KeyEventArgs(Keyboard.Key.BackSpace, false, false, true, false, false, 0));
                input.KeyUp(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
            }

            try
            {
                edit.TextRope = new Rope.Leaf("one two three");
                edit.CursorPosition = new TextEdit.CursorPos(edit.TextLength, TextEdit.LineBreakBias.Top);
                Press(edit);
                Assert.That(Rope.Collapse(edit.TextRope), Is.EqualTo("one two "), "The last word stayed.");
                Assert.That(edit.CursorPosition.Index, Is.EqualTo(edit.TextLength));
                Assert.That(edit.SelectionLength, Is.Zero, "Nothing is left selected.");
                Press(edit);
                Assert.That(Rope.Collapse(edit.TextRope), Is.EqualTo("one "));
                Assert.That(heard, Is.EqualTo(new[] { "one two ", "one " }), "Each press is one change.");

                // Away from the end the engine's own key works; one press still takes one word.
                edit.TextRope = new Rope.Leaf("one two three");
                edit.CursorPosition = new TextEdit.CursorPos(7, TextEdit.LineBreakBias.Top);
                Press(edit);
                Assert.That(Rope.Collapse(edit.TextRope), Is.EqualTo("one  three"));

                // A second box works from its first press, an empty one is left alone, and so is one that can't be edited.
                steps.TextRope = new Rope.Leaf("four five");
                steps.CursorPosition = new TextEdit.CursorPos(steps.TextLength, TextEdit.LineBreakBias.Top);
                Press(steps);
                Assert.That(Rope.Collapse(steps.TextRope), Is.EqualTo("four "));
                Press(steps);
                Press(steps);
                Assert.That(Rope.Collapse(steps.TextRope), Is.Empty);

                steps.TextRope = new Rope.Leaf("read only");
                steps.CursorPosition = new TextEdit.CursorPos(steps.TextLength, TextEdit.LineBreakBias.Top);
                steps.Editable = false;
                Press(steps);
                Assert.That(Rope.Collapse(steps.TextRope), Is.EqualTo("read only"));
            }
            finally
            {
                window.Close();
            }
        });

        await pair.CleanReturnAsync();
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
