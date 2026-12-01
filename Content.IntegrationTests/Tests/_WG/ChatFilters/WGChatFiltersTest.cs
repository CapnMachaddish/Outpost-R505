#nullable enable
using System.Numerics;
using Content.Client._WG.ChatFade;
using Content.Client._WG.ChatFilters;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._WG.ChatFade;
using Content.Shared._WG.ChatFilters;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatFilters;

/// <summary>
/// The chat filters mark the lines that mention them, the filter popup shows them, and a faded chat window keeps
/// those lines bright.
/// </summary>
[TestFixture]
[TestOf(typeof(WGChatFiltersUIController))]
public sealed class WGChatFiltersTest
{
    [Test]
    public async Task FiltersMarkLinesAndAFadedWindowKeepsThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var cfg = client.CfgMan;

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var chat = ui.GetUIController<ChatUIController>();
            var filters = ui.GetUIController<WGChatFiltersUIController>();
            var fade = ui.GetUIController<WGChatFadeUIController>();
            var quickBefore = cfg.GetCVar(WGChatFilterCVars.Quick);
            var termsBefore = cfg.GetCVar(WGChatFilterCVars.Terms);
            ResizableChatBox? box = null;

            try
            {
                cfg.SetCVar(WGChatFilterCVars.Quick, string.Empty);
                cfg.SetCVar(WGChatFilterCVars.Terms, string.Empty);
                filters.SetIdentity(new WGChatIdentity("Ada Lovelace", "Chief Engineer"));
                Assert.That(filters.Matcher.IsEmpty, Is.True, "Nothing is looked for until a filter is switched on.");

                // One click on a quick filter, and a word of the player's own.
                filters.SetQuick(WGChatQuickFilter.FirstName, true);
                Assert.That(filters.IsOn(WGChatQuickFilter.FirstName), Is.True);
                Assert.That(cfg.GetCVar(WGChatFilterCVars.Quick), Is.EqualTo("FirstName"));
                Assert.That(filters.Matcher.Terms, Is.EqualTo(new[] { "Ada" }));
                Assert.That(filters.AddTerm("reactor core"), Is.True);
                Assert.That(filters.AddTerm("Reactor Core"), Is.False, "The same term in other capitals was added twice.");
                Assert.That(filters.Terms, Is.EqualTo(new[] { "reactor core" }));

                // The quick filter follows the character.
                filters.SetIdentity(new WGChatIdentity("Bob Hale"));
                Assert.That(filters.Matcher.Terms, Is.EquivalentTo(new[] { "Bob", "reactor core" }));
                filters.SetIdentity(new WGChatIdentity("Ada Lovelace", "Chief Engineer"));

                // A line that mentions a term has the words coloured and is marked.
                var hit = new ChatMessage(ChatChannel.Local, "Ada, the reactor core is hot",
                    "[bold]Bob[/bold] says, \"Ada, the reactor core is hot\"", NetEntity.Invalid, null);
                Assert.That(filters.Apply(hit), Is.True);
                Assert.That(WGChatFilterMatcher.IsHit(FormattedMessage.FromMarkupOrThrow(hit.WrappedMessage)), Is.True);
                Assert.That(FormattedMessage.RemoveMarkupOrThrow(hit.WrappedMessage), Is.EqualTo("Bob says, \"Ada, the reactor core is hot\""));

                // The speaker's own name in the wrap is not a mention.
                var miss = new ChatMessage(ChatChannel.Local, "nothing to report",
                    "[bold]Ada Lovelace[/bold] says, \"nothing to report\"", NetEntity.Invalid, null);
                Assert.That(filters.Apply(miss), Is.False);
                Assert.That(miss.WrappedMessage, Does.Not.Contain(WGChatFilterMatcher.HitAttribute));

                // The filter popup shows the filters where the keyword box was.
                var popup = new ChannelFilterPopup();
                var panel = popup.WgFilters;
                Assert.That(panel.Quick[WGChatQuickFilter.FirstName].Pressed, Is.True);
                Assert.That(panel.Quick[WGChatQuickFilter.FirstName].Text, Does.Contain("Ada"));
                Assert.That(panel.Quick[WGChatQuickFilter.LastName].Pressed, Is.False);
                Assert.That(panel.Quick[WGChatQuickFilter.LastName].Text, Does.Contain("Lovelace"));
                Assert.That(panel.TermRows.ChildCount, Is.EqualTo(1));

                filters.RemoveTerm("reactor core");
                Assert.That(filters.Terms, Is.Empty);

                // Faded, the window keeps the marked line bright and dims the rest, including a line that arrives.
                cfg.SetCVar(WGChatFadeCVars.FadeAll, true);
                box = new ResizableChatBox { SetSize = new Vector2(500, 300) };
                ui.WindowRoot.AddChild(box);
                box.ChatWindowPanel.PanelOverride = new StyleBoxFlat { BackgroundColor = Color.Black };
                box.AddLine(hit.WrappedMessage, Color.White);
                box.AddLine(miss.WrappedMessage, Color.White);
                var log = box.WgLog;

                fade.Advance(box, true, 5f);
                Assert.That(fade.Progress, Is.EqualTo(1f));
                Assert.That(fade.TextAlpha, Is.EqualTo(WGChatFade.FadedWindow).Within(0.0001f));
                Assert.That(LineAlpha(log.GetMessage(^1)), Is.EqualTo(WGChatFade.FadedWindow).Within(0.01f), "An unmatched line stayed bright.");
                Assert.That(LineAlpha(log.GetMessage(^2)), Is.EqualTo(1f).Within(0.001f), "A matched line was faded.");
                Assert.That(((StyleBoxFlat) box.ChatWindowPanel.PanelOverride!).BackgroundColor.A, Is.Zero);
                Assert.That(box.ChatInput.Modulate.A, Is.EqualTo(WGChatFade.FadedWindow).Within(0.01f));
                Assert.That(box.WgTabBar.Modulate.A, Is.EqualTo(WGChatFade.FadedWindow).Within(0.01f));

                box.AddLine("[bold]Bob[/bold] says, \"later\"", Color.White);
                Assert.That(LineAlpha(log.GetMessage(^1)), Is.EqualTo(WGChatFade.FadedWindow).Within(0.01f), "A line that arrived while faded was bright.");
                box.AddLine(hit.WrappedMessage, Color.White);
                Assert.That(LineAlpha(log.GetMessage(^1)), Is.EqualTo(1f).Within(0.001f), "A matched line that arrived while faded was dimmed.");

                // The cursor comes back: everything is as it was.
                fade.Advance(box, false, 5f);
                Assert.That(fade.Progress, Is.Zero);
                Assert.That(fade.TextAlpha, Is.EqualTo(1f));
                for (var i = 1; i <= 4; i++)
                {
                    Assert.That(LineAlpha(log.GetMessage(^i)), Is.EqualTo(1f).Within(0.001f), $"Line {i} from the end didn't come back.");
                    Assert.That(WGChatFade.IsFaded(log.GetMessage(^i)), Is.False, $"Line {i} from the end still carries the fade.");
                }

                Assert.That(((StyleBoxFlat) box.ChatWindowPanel.PanelOverride!).BackgroundColor.A,
                    Is.EqualTo(cfg.GetCVar(CCVars.ChatWindowOpacity)).Within(0.001f));
                Assert.That(box.ChatInput.Modulate.A, Is.EqualTo(1f));

                // With only the background set to fade, the text and the input line stay.
                cfg.SetCVar(WGChatFadeCVars.FadeAll, false);
                cfg.SetCVar(WGChatFadeCVars.FadeBackground, true);
                fade.Advance(box, true, 5f);
                Assert.That(((StyleBoxFlat) box.ChatWindowPanel.PanelOverride!).BackgroundColor.A, Is.Zero);
                Assert.That(fade.TextAlpha, Is.EqualTo(1f));
                Assert.That(box.ChatInput.Modulate.A, Is.EqualTo(1f));
                fade.Advance(box, false, 5f);
            }
            finally
            {
                cfg.SetCVar(WGChatFadeCVars.FadeAll, false);
                cfg.SetCVar(WGChatFadeCVars.FadeBackground, false);
                cfg.SetCVar(WGChatFilterCVars.Quick, quickBefore);
                cfg.SetCVar(WGChatFilterCVars.Terms, termsBefore);
                filters.RefreshIdentity();
                if (box != null)
                {
                    box.Orphan();
                    chat.UnregisterChat(box);
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The alpha of a chat line's own colour, the first colour tag in it.</summary>
    private static float LineAlpha(FormattedMessage line)
    {
        foreach (var node in line.Nodes)
        {
            if (node.Name == "color" && !node.Closing && node.Value.TryGetColor(out var color))
                return color.Value.A;
        }

        throw new AssertionException("The line has no colour.");
    }
}
