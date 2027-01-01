#nullable enable
using System.Collections.Generic;
using System.Text;
using Content.Client._WG.NanoChat;
using Content.Client._WG.Stylesheets;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.NanoChat;

/// <summary>
/// Every font ColoTalk draws with has the picker's emoji (#982): the message box, plain and animated bubbles, and the
/// font tags game chat uses. A missing one draws the replacement mark.
/// </summary>
[TestFixture]
[TestOf(typeof(WGEmojiFontSystem))]
public sealed class WGEmojiFontTest
{
    [Test]
    public async Task EmojiFontsHaveGlyphs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var cache = client.ResolveDependency<IResourceCache>();
            var ui = client.ResolveDependency<IUserInterfaceManager>();

            // A plain bubble: the label must let its font tag through (the plain SetMessage drops it), and the tag
            // must resolve to a font with emoji.
            var tags = client.ResolveDependency<MarkupTagManager>();
            Assert.That(tags.TryGetMarkupTagHandler("font", NanoChatMessageBubble.MessageTags, out _),
                "A message bubble's label must allow the font tag, or its emoji draw as the missing-glyph mark.");

            var message = FormattedMessage.FromMarkupPermissive($"[font=\"Default\"]{FormattedMessage.EscapeText(WGEmojiPicker.Emoji[0])}[/font]");
            var context = new Stack<Font>();
            context.Push(cache.GetFont("/Fonts/NotoSans/NotoSans-Regular.ttf", 12));
#pragma warning disable CS0618
            var bubble = FontTag.CreateFont(context, message.Nodes[0], cache, client.ResolveDependency<IPrototypeManager>(),
                message.Nodes[0].Value.StringValue ?? FontTag.DefaultFont);
#pragma warning restore CS0618

            // The message box and an animated bubble take their font from the stylesheet.
            var input = new LineEdit();
            input.AddStyleClass(StyleWolfgate.StyleClassEmojiInput);
            var animated = new NanoChatEffectText();
            ui.StateRoot.AddChild(input);
            ui.StateRoot.AddChild(animated);
            input.ForceRunStyleUpdate();
            animated.ForceRunStyleUpdate();

            var fonts = new Dictionary<string, Font?>
            {
                ["emoji font"] = cache.GetFont(WGEmojiFontSystem.EmojiFont, 12),
                ["bubble font tag"] = bubble,
                ["picker stack"] = WGEmojiFontSystem.Stack(12),
                ["message box"] = input.TryGetStyleProperty<Font>("font", out var inputFont) ? inputFont : null,
                ["animated bubble"] = animated.TryGetStyleProperty<Font>("font", out var animatedFont) ? animatedFont : null,
            };

            Assert.Multiple(() =>
            {
                foreach (var (name, font) in fonts)
                {
                    Assert.That(font, Is.Not.Null, $"The {name} has no font.");
                    if (font == null)
                        continue;

                    foreach (var emoji in WGEmojiPicker.Emoji)
                    {
                        Assert.That(font.GetCharMetrics(Rune.GetRuneAt(emoji, 0), 1f, fallback: false), Is.Not.Null,
                            $"The {name} lacks {emoji}.");
                    }

                    if (name != "emoji font")
                        Assert.That(font.GetCharMetrics(new Rune('你'), 1f, fallback: false), Is.Not.Null, $"The {name} lacks Chinese.");
                }
            });

            input.Orphan();
            animated.Orphan();
        });

        await pair.CleanReturnAsync();
    }
}
