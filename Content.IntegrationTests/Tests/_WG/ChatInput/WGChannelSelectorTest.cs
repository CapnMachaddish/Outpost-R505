#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared._WG.ChatInput;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ChatInput;

/// <summary>The channel list: descriptions, its columns, a remembered radio channel, and the override marker.</summary>
[TestFixture]
[TestOf(typeof(ChannelSelectorButton))]
public sealed class WGChannelSelectorTest
{
    [Test]
    public async Task PickedRadioChannelSendsWithItsKey()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var engineering = client.ProtoMan.Index<RadioChannelPrototype>("Engineering");
            var button = new ChannelSelectorButton();

            Assert.That(button.WgRadioPrefix(), Is.EqualTo(";"), "With no channel picked, Radio uses the main channel.");

            button.WgSelectRadio(engineering);
            Assert.Multiple(() =>
            {
                Assert.That(button.SelectedChannel, Is.EqualTo(ChatSelectChannel.Radio));
                Assert.That(button.WgRadioPrefix(), Is.EqualTo($":{engineering.KeyCode} "));
            });

            // Shows the picked channel, and marks a typed prefix that goes elsewhere.
            button.UpdateChannelSelectButton(ChatSelectChannel.Radio, null);
            Assert.That(button.Text, Is.EqualTo(client.ResolveDependency<ILocalizationManager>().GetString(engineering.Name)));
            button.UpdateChannelSelectButton(ChatSelectChannel.OOC, null);
            Assert.That(button.ToolTip, Is.Not.Null.And.Not.Empty, "A prefix overriding the selection should say so.");

            button.Select(ChatSelectChannel.Local);
            Assert.That(button.WgRadioPrefix(), Is.EqualTo(";"), "Leaving Radio forgets the picked channel.");

            // With room to spare the button keeps the channel's name and only its bar moves; below a fifth of the
            // limit the count takes the name's place, then turns red past it.
            button.UpdateChannelSelectButton(ChatSelectChannel.Local, null);
            var name = button.Text;
            var color = button.Modulate;
            Assert.That(button.WgIconTexture, Is.Not.Null, "The button should show the channel's icon.");
            Assert.That(button.WgBarFill, Is.EqualTo(1f), "The bar is there and full while nothing is typed.");
            button.WgSetRemaining(800, 1000);
            Assert.Multiple(() =>
            {
                Assert.That(button.WgBarFill, Is.EqualTo(0.8f).Within(0.001f));
                Assert.That(button.Text, Is.EqualTo(name), "With room to spare the name should stay.");
                Assert.That(button.Modulate, Is.EqualTo(color));
                Assert.That(button.ToolTip, Does.Contain(name!), "The tooltip should still name the channel.");
            });
            button.WgSetRemaining(199, 1000);
            Assert.That(button.Text, Is.EqualTo("199"));
            Assert.That(button.Modulate, Is.EqualTo(StyleNano.ConcerningOrangeFore));
            button.WgSetRemaining(-1, 1000);
            Assert.That(button.Text, Is.EqualTo("-1"));
            Assert.That(button.Modulate, Is.EqualTo(StyleNano.DangerousRedFore));

            // A prefix typed meanwhile changes what the count stands in for, not the count.
            button.UpdateChannelSelectButton(ChatSelectChannel.OOC, null);
            Assert.That(button.Text, Is.EqualTo("-1"));
            button.WgSetRemaining(null, 1000);
            Assert.That(button.WgBarFill, Is.EqualTo(1f), "Emptying the box fills the bar again.");
            Assert.That(button.Text, Does.Contain(ChannelSelectorButton.ChannelSelectorName(ChatSelectChannel.OOC)));
            button.UpdateChannelSelectButton(ChatSelectChannel.Local, null);
            Assert.That(button.Text, Is.EqualTo(name));
            Assert.That(button.Modulate, Is.EqualTo(color));

            // The setting can show the count all the time, or never.
            var cfg = client.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(WGChatInputCVars.ShowRemaining, (int) WGChatRemainingMode.Always);
            button.WgSetRemaining(800, 1000);
            Assert.That(button.Text, Is.EqualTo("800"));
            cfg.SetCVar(WGChatInputCVars.ShowRemaining, (int) WGChatRemainingMode.Never);
            button.WgSetRemaining(100, 1000);
            Assert.That(button.Text, Is.EqualTo(name));
            Assert.That(button.Modulate, Is.EqualTo(StyleNano.ConcerningOrangeFore), "Never still warns in colour.");
            cfg.SetCVar(WGChatInputCVars.ShowRemaining, (int) WGChatRemainingMode.BelowFifth);
            button.WgSetRemaining(null, 1000);

            // Every channel in the list says what it's for.
            foreach (var channel in ChannelSelectorPopup.ChannelSelectorOrder)
            {
                var item = new ChannelSelectorItemButton(channel);
                Assert.That(item.ToolTip, Is.Not.Null.And.Not.Empty, $"{channel} has no description.");
            }

            // The list stands in columns: talk near you with the out-of-character channels beneath, and beside them
            // Radio with the player's radio channels, sorted by name.
            var loc = client.ResolveDependency<ILocalizationManager>();
            var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            var medical = client.ProtoMan.Index<RadioChannelPrototype>("Medical");
            chat.WgRadioChannelsOverride = new List<RadioChannelPrototype> { medical, engineering };
            try
            {
                var popup = button.Popup;
                popup.SetChannels(ChatSelectChannel.Local | ChatSelectChannel.Whisper | ChatSelectChannel.Emotes
                                  | ChatSelectChannel.Subtle | ChatSelectChannel.Radio | ChatSelectChannel.LOOC
                                  | ChatSelectChannel.SubtleOOC | ChatSelectChannel.OOC);

                Assert.That(popup.WgColumns, Has.Count.EqualTo(2));
                Assert.That(popup.WgColumns.All(c => c.Orientation == BoxContainer.LayoutOrientation.Vertical), Is.True);
                Assert.That(popup.WgColumns[0].Children.OfType<ChannelSelectorItemButton>().Select(b => b.Channel), Is.EqualTo(new[]
                {
                    ChatSelectChannel.Local, ChatSelectChannel.Whisper, ChatSelectChannel.Emotes, ChatSelectChannel.Subtle,
                    ChatSelectChannel.LOOC, ChatSelectChannel.SubtleOOC, ChatSelectChannel.OOC,
                }));
                Assert.That(popup.WgColumns[1].Children.OfType<ChannelSelectorItemButton>().Select(b => b.Channel),
                    Is.EqualTo(new[] { ChatSelectChannel.Radio }));
                Assert.That(popup.WgColumns[1].Children.First(), Is.InstanceOf<ChannelSelectorItemButton>(), "Radio heads its column.");
                Assert.That(popup.WgRadioRows.Select(r => r.Text), Is.EqualTo(new[] { engineering, medical }
                    .Select(r => loc.GetString("wg-chat-selector-radio-row", ("key", r.KeyCode), ("name", loc.GetString(r.Name))))));
                Assert.That(popup.WgRadioRows.All(r => r.Parent == popup.WgColumns[1]), Is.True);

                // Solid, and sized by what it holds.
                Assert.That(popup.WgColumns[0].Parent!.Modulate.A, Is.EqualTo(1f));
                Assert.That(popup.WgContentSize().Y, Is.GreaterThan(0));

                // A channel that goes away leaves the list, and the others keep their order.
                popup.SetChannels(ChatSelectChannel.Local | ChatSelectChannel.OOC);
                Assert.That(popup.WgColumns, Has.Count.EqualTo(1));
                Assert.That(popup.WgRadioRows, Is.Empty);
                Assert.That(popup.WgColumns[0].Children.OfType<ChannelSelectorItemButton>().Select(b => b.Channel),
                    Is.EqualTo(new[] { ChatSelectChannel.Local, ChatSelectChannel.OOC }));
            }
            finally
            {
                chat.WgRadioChannelsOverride = null;
            }

            // The list opens left of the button, clear of the chat window the button sits on, with its foot level with
            // the button's. A window whose box stands away from the button doesn't move it. With no room on the left it
            // opens right of the window, or above the button, and never off the screen.
            var screen = new Vector2(1280, 720);
            var size = new Vector2(400, 300);
            var topRight = new UIBox2(800, 0, 1280, 400);
            var topLeft = new UIBox2(0, 0, 480, 400);
            var wide = new UIBox2(0, 0, 1280, 400);
            var elsewhere = new UIBox2(0, 0, 1280, 720);
            Assert.Multiple(() =>
            {
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(810, 370), 30, topRight, size, screen), Is.EqualTo(new Vector2(396, 100)));
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(810, 100), 30, topRight, size, screen), Is.EqualTo(new Vector2(396, 0)));
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(810, 370), 30, elsewhere, size, screen), Is.EqualTo(new Vector2(406, 100)),
                    "A chat window whose box doesn't sit around the button put the list away from it.");
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(10, 370), 30, topLeft, size, screen), Is.EqualTo(new Vector2(484, 100)));
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(10, 370), 30, wide, size, screen), Is.EqualTo(new Vector2(10, 70)));
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(900, 650), 30, null, size, screen), Is.EqualTo(new Vector2(496, 380)));
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(100, 100), 30, null, size, screen), Is.EqualTo(new Vector2(100, 130)));
                Assert.That(ChannelSelectorButton.WgPopupOrigin(new Vector2(500, 200), 30, null, new Vector2(400, 900), screen), Is.EqualTo(new Vector2(96, 0)));
            });
        });

        await pair.CleanReturnAsync();
    }
}
