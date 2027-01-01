#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatTabs;
using Content.Client.UserInterface.Controls;
using Content.Shared.CCVar;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Radio.EntitySystems;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.ChatTabs;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatTabs;

/// <summary>
/// Chat tabs filter the in-game chat box, are edited and saved, and the log pops out into its own window and back.
/// </summary>
[TestFixture]
[TestOf(typeof(ChatTabsUIController))]
public sealed class ChatTabsTest : InteractionTest
{
    // The default tabs.
    private const int All = 0;
    private const int Local = 1;
    private const int Radio = 2;
    private const int Ooc = 3;

    private static readonly ProtoId<RadioChannelPrototype> Common = "Common";
    private static readonly ProtoId<RadioChannelPrototype> Traffic = "Traffic";

    private IUserInterfaceManager _ui = default!;
    private IConfigurationManager _cfg = default!;
    private ChatUIController _chat = default!;
    private ChatTabsUIController _tabs = default!;
    private ChatLogPopoutUIController _popout = default!;
    private ChatBox _box = default!;
    private OutputPanel _log = default!;

    /// <summary>Loads the default tabs. The All tab is put back on every channel unless <paramref name="defaultAll"/>.</summary>
    private async Task Prepare(bool defaultAll = false)
    {
        _ui = Client.ResolveDependency<IUserInterfaceManager>();
        _cfg = Client.ResolveDependency<IConfigurationManager>();

        await Client.WaitPost(() =>
        {
            _chat = _ui.GetUIController<ChatUIController>();
            _tabs = _ui.GetUIController<ChatTabsUIController>();
            _popout = _ui.GetUIController<ChatLogPopoutUIController>();
            _box = ((InGameScreen) _ui.ActiveScreen!).ChatBox;
            _log = _box.FindControl<OutputPanel>("Contents");

            _chat.History.Clear();
            _tabs.Load(string.Empty);

            // The default All tab leaves OOC out; most tests here count every line the log holds.
            if (!defaultAll)
                _tabs.SetChannels(All, ChatTab.AllChannels);
        });
    }

    [TearDown]
    public async Task ChatTabsTearDown()
    {
        await Client.WaitPost(() =>
        {
            if (_box.WgLogPoppedOut)
                _popout.Toggle(_box);

            _tabs.SetCollapsed(false);
            _chat.History.Clear();
            _cfg.SetCVar(WolfgateCVars.ChatTabs, string.Empty);
            _tabs.Load(string.Empty);
        });
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;

            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    private void Say(ChatChannel channel, string text)
    {
        _chat.ProcessChatMessage(new ChatMessage(channel, text, text, NetEntity.Invalid, null), speechBubble: false);
    }

    /// <summary>
    /// The log shows exactly the history on the selected tab's channels: <paramref name="shown"/> among it, none of
    /// <paramref name="hidden"/>. The server sends lines of its own while a test runs (a tip on OOC, say), so the
    /// count is taken from the history rather than fixed.
    /// </summary>
    private void AssertLogShowsSelectedTab(string[] shown, string[] hidden)
    {
        var channels = _tabs.SelectedTab.Channels;
        var visible = _chat.History.Select(h => h.Msg).Where(msg => (msg.Channel & channels) != 0).Select(msg => msg.Message).ToList();
        Assert.That(visible, Is.SupersetOf(shown));
        Assert.That(visible.Intersect(hidden), Is.Empty);
        Assert.That(_log.EntryCount, Is.EqualTo(visible.Count),
            () => $"the log shows the selected tab's lines; history: {string.Join(", ", _chat.History.Select(h => $"{h.Msg.Channel}: {h.Msg.Message}"))}");
    }

    [Test]
    public async Task TabsFilterTheLog()
    {
        await Prepare();

        await Client.WaitAssertion(() =>
        {
            Assert.That(_tabs.Tabs, Has.Count.EqualTo(4));
            Assert.That(_box.WgTabBar.IsInsideTree);
            Assert.That(_log.EntryCount, Is.Zero);

            Say(ChatChannel.OOC, "ooc one");
            Say(ChatChannel.Local, "local one");
            Say(ChatChannel.Radio, "radio one");
            Assert.That(_log.EntryCount, Is.EqualTo(3), "the All tab shows every channel");

            _tabs.Select(Ooc);
            Assert.That(_log.EntryCount, Is.EqualTo(1), "the OOC tab shows OOC only");

            _tabs.Select(Local);
            Assert.That(_log.EntryCount, Is.EqualTo(1));

            // A message the selected tab hides is counted on the tabs that show it.
            Say(ChatChannel.OOC, "ooc two");
            Assert.That(_log.EntryCount, Is.EqualTo(1));
            Assert.That(_tabs.Unread(_tabs.Tabs[Ooc]), Is.EqualTo(1));
            Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.EqualTo(1));
            Assert.That(_tabs.Unread(_tabs.Tabs[Radio]), Is.Zero);
            Assert.That(_tabs.Unread(_tabs.Tabs[Local]), Is.Zero);

            // A message the selected tab shows isn't unread anywhere.
            Say(ChatChannel.Local, "local two");
            Assert.That(_log.EntryCount, Is.EqualTo(2));
            Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.EqualTo(1));

            // Reading it on one tab clears it from every tab that shows it.
            _tabs.Select(Ooc);
            Assert.That(_log.EntryCount, Is.EqualTo(2));
            Assert.That(_tabs.Unread(_tabs.Tabs[Ooc]), Is.Zero);
            Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.Zero);

            _tabs.Select(All);
            Assert.That(_log.EntryCount, Is.EqualTo(5));
            Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.Zero);
        });
    }

    /// <summary>The default All tab leaves OOC to its own tab, and a saved tab on every channel loses OOC once.</summary>
    [Test]
    public async Task AllTabLeavesOocOutByDefault()
    {
        await Prepare(defaultAll: true);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_tabs.Tabs[All].Channels, Is.EqualTo(ChatTab.DefaultAllChannels));

            Say(ChatChannel.OOC, "ooc");
            Say(ChatChannel.Local, "local");
            AssertLogShowsSelectedTab(new[] { "local" }, new[] { "ooc" });
            Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.Zero, "the All tab doesn't count OOC");
            Assert.That(_tabs.Unread(_tabs.Tabs[Ooc]), Is.GreaterThanOrEqualTo(1));

            // Tabs saved before the change: one still on every channel loses OOC, once.
            _cfg.SetCVar(WolfgateCVars.ChatTabsAllOocRemoved, false);
            _tabs.Load("All=*|Mine=OOC");
            Assert.That(_tabs.Tabs[0].Channels, Is.EqualTo(ChatTab.DefaultAllChannels));
            Assert.That(_tabs.Tabs[1].Channels, Is.EqualTo(ChatChannel.OOC));
            Assert.That(_cfg.GetCVar(WolfgateCVars.ChatTabs), Is.EqualTo("All=*,-OOC,-DiscordOOC|Mine=OOC"));

            // After that, a tab put back on every channel stays there.
            _tabs.Load("All=*|Mine=OOC");
            Assert.That(_tabs.Tabs[0].Channels, Is.EqualTo(ChatTab.AllChannels));
        });
    }

    /// <summary>Discord's OOC is a channel of its own, and a tab saved before it was shows it where it shows OOC, once.</summary>
    [Test]
    public async Task DiscordOocFollowsOocOnSavedTabs()
    {
        await Prepare();

        await Client.WaitAssertion(() =>
        {
            _cfg.SetCVar(WolfgateCVars.ChatTabsDiscordOocAdded, false);
            _tabs.Load("All=*,-OOC|Mine=OOC|Close=Local");
            Assert.Multiple(() =>
            {
                Assert.That(_tabs.Tabs[0].Channels, Is.EqualTo(ChatTab.DefaultAllChannels));
                Assert.That(_tabs.Tabs[1].Channels, Is.EqualTo(ChatChannel.OOC | ChatChannel.DiscordOOC));
                Assert.That(_tabs.Tabs[2].Channels, Is.EqualTo(ChatChannel.Local));
            });

            // Taken off after that, it stays off, and only the relayed lines go.
            _tabs.Load("Mine=OOC");
            Say(ChatChannel.OOC, "from the game");
            Say(ChatChannel.DiscordOOC, "from discord");
            AssertLogShowsSelectedTab(new[] { "from the game" }, new[] { "from discord" });
        });
    }

    /// <summary>The filter button's checkboxes show the selected tab and edit it.</summary>
    [Test]
    public async Task FilterPopupEditsTheSelectedTab()
    {
        await Prepare();
        await RunTicks(3);

        var popup = _box.ChatInput.FilterButton.Popup;
        await Client.WaitAssertion(() =>
        {
            Say(ChatChannel.OOC, "ooc");
            Say(ChatChannel.Local, "local");

            _tabs.Select(Local);
            Assert.That(popup.IsActive(ChatChannel.Local));
            Assert.That(popup.IsActive(ChatChannel.OOC), Is.False);
            AssertLogShowsSelectedTab(new[] { "local" }, new[] { "ooc" });
        });

        await ClickControl(_box.ChatInput.FilterButton);
        await RunTicks(3);
        Assert.That(popup.Visible);

        var checkbox = Descendants(popup).OfType<ChannelFilterCheckbox>().Single(c => c.Channel == ChatChannel.OOC);
        await ClickControl(checkbox);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_tabs.Tabs[Local].Channels & ChatChannel.OOC, Is.EqualTo(ChatChannel.OOC));
            Assert.That(popup.IsActive(ChatChannel.OOC));
            AssertLogShowsSelectedTab(new[] { "ooc", "local" }, Array.Empty<string>());
            Assert.That(_cfg.GetCVar(WolfgateCVars.ChatTabs), Does.Contain("Local=Local,Whisper,Emotes,Subtle,OOC|"));
            popup.Close();
        });
    }

    /// <summary>The tab row: a click selects, a right-click opens the tab's settings, + adds a tab.</summary>
    [Test]
    public async Task TabRowIsClickable()
    {
        await Prepare();
        await RunTicks(3);

        Button TabButton(string name) => Descendants(_box.WgTabBar).OfType<Button>().Single(b => b.Text == name);
        ChatTabPopup Settings() => _ui.ModalRoot.Children.OfType<ChatTabPopup>().Single();
        var loc = Client.ResolveDependency<ILocalizationManager>();
        Button SettingsButton(string id) =>
            Descendants(Settings()).OfType<Button>().Single(b => b.Text == loc.GetString(id));

        await ClickControl(TabButton("OOC"));
        Assert.That(_tabs.Selected, Is.EqualTo(Ooc));
        Assert.That(TabButton("OOC").Pressed);
        Assert.That(TabButton("All").Pressed, Is.False);

        // Clicking the selected tab again leaves it selected.
        await ClickControl(TabButton("OOC"));
        Assert.That(TabButton("OOC").Pressed);

        await ClickControl(TabButton("Radio"), EngineKeyFunctions.UIRightClick);
        await RunTicks(3);
        Assert.That(Settings().Visible);
        Assert.That(_tabs.Selected, Is.EqualTo(Ooc), "editing a tab doesn't select it");

        await ClickControl(Descendants(Settings()).OfType<CheckBox>()
            .Single(c => c.Text == loc.GetString("hud-chatbox-channel-OOC")));
        Assert.That(_tabs.Tabs[Radio].Channels, Is.EqualTo(ChatChannel.Radio | ChatChannel.OOC));

        await ClickControl(SettingsButton("wg-chat-tabs-settings-none"));
        Assert.That(_tabs.Tabs[Radio].Channels, Is.EqualTo(ChatChannel.None));

        await ClickControl(SettingsButton("wg-chat-tabs-settings-delete"));
        Assert.That(_tabs.Tabs.Select(t => t.Name), Is.EqualTo(new[] { "All", "Local", "OOC" }));
        Assert.That(_tabs.SelectedTab.Name, Is.EqualTo("OOC"), "the selection follows its tab");
        Assert.That(Settings().Visible, Is.False);

        await ClickControl(TabButton("+"));
        await RunTicks(3);
        Assert.That(_tabs.Tabs, Has.Count.EqualTo(4));
        Assert.That(_tabs.Selected, Is.EqualTo(3));
        Assert.That(Settings().Visible, "a new tab opens its settings");
        await Client.WaitPost(() => Settings().Close());
    }

    /// <summary>A row with more tabs than fit scrolls to keep the selected tab in view.</summary>
    [Test]
    public async Task TabRowScrollsToTheSelectedTab()
    {
        await Prepare();
        await Client.WaitPost(() =>
        {
            while (_tabs.Add() != null)
            {
            }
        });
        await RunTicks(5);

        var strip = Descendants(_box.WgTabBar).OfType<ChatTabStrip>().Single();
        var buttons = strip.Children.OfType<BoxContainer>().Single();

        void AssertSelectedInView()
        {
            var button = buttons.GetChild(_tabs.Selected);
            Assert.That(button.Position.X, Is.GreaterThanOrEqualTo(strip.Offset - 0.5f));
            Assert.That(button.Position.X + button.Size.X,
                Is.LessThanOrEqualTo(strip.Offset + strip.Size.X + 0.5f));

            // The row is drawn where it is scrolled to, not only told to go there.
            Assert.That(buttons.Position.X, Is.EqualTo(-MathF.Round(strip.Offset)).Within(1f));
        }

        await Client.WaitAssertion(() =>
        {
            Assert.That(strip.Overflows, "the tabs don't fit");
            Assert.That(_tabs.Selected, Is.EqualTo(ChatTab.MaxTabs - 1));
            Assert.That(strip.Offset, Is.GreaterThan(0));
            Assert.That(strip.MoreLeft, "the cue shows tabs past the left edge");
            AssertSelectedInView();
        });

        await Client.WaitPost(() => _tabs.Select(All));
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(strip.Offset, Is.Zero);
            Assert.That(strip.MoreLeft, Is.False);
            Assert.That(strip.MoreRight, "the cue shows tabs past the right edge");
            AssertSelectedInView();
        });
    }

    /// <summary>The tab row stands as tall as its tabs, and every tab is laid out level with the first from the start.</summary>
    [Test]
    public async Task TabRowIsLevelFromTheStart()
    {
        await Prepare();
        await RunTicks(3);

        await Client.WaitAssertion(() =>
        {
            var strip = Descendants(_box.WgTabBar).OfType<ChatTabStrip>().Single();
            var buttons = strip.Children.OfType<BoxContainer>().Single().Children.ToList();
            Assert.That(buttons, Has.Count.EqualTo(_tabs.Tabs.Count));
            Assert.That(strip.Size.Y, Is.GreaterThanOrEqualTo(buttons.Max(b => b.DesiredSize.Y)), "the row clips its tabs");
            foreach (var button in buttons)
            {
                Assert.That(button.Position.Y, Is.Zero.Within(0.5f));
                Assert.That(button.Size.Y, Is.EqualTo(strip.Size.Y).Within(0.5f));
                Assert.That(button.Size.X, Is.EqualTo(button.DesiredSize.X).Within(0.5f), "a tab was laid out at a stale width");
            }
        });
    }

    /// <summary>
    /// The collapse button hides the log and shrinks the floating chat box to its tabs and input line. Lines on the
    /// selected tab count as unread until it opens again.
    /// </summary>
    [Test]
    public async Task CollapseHidesTheLogAndCountsUnread()
    {
        await Prepare();
        await RunTicks(3);

        if (!_box.WgCanCollapse)
        {
            Assert.That(_box.WgTabBar.CollapseButton.Visible, Is.False, "only the floating chat box collapses");
            return;
        }

        var minSize = _box.MinSize;
        var marginBottom = _box.GetValue<float>(LayoutContainer.MarginBottomProperty);
        Assert.That(_box.WgTabBar.CollapseButton.Visible);

        await ClickControl(_box.WgTabBar.CollapseButton);
        await RunTicks(3);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_tabs.Collapsed);
            Assert.That(_box.WgCollapsed);
            Assert.That(_log.Visible, Is.False);
            Assert.That(_box.WgTabBar.Visible, "the tabs stay, with their unread counts");
            Assert.That(_box.Size.Y, Is.LessThan(120), "the floating chat box shrinks to its tabs and input line");
            Assert.That(_box.Size.Y, Is.GreaterThan(20));

            Say(ChatChannel.Local, "unseen");
            Assert.That(_tabs.Unread(_tabs.SelectedTab), Is.GreaterThanOrEqualTo(1), "a line on the selected tab went unseen");
        });

        // As the key does.
        await Client.WaitPost(() => _tabs.ToggleCollapsed());
        await RunTicks(3);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_box.WgCollapsed, Is.False);
            Assert.That(_log.Visible);
            Assert.That(_tabs.Unread(_tabs.SelectedTab), Is.Zero, "opened, the selected tab's lines are on show");
            Assert.That(_box.MinSize, Is.EqualTo(minSize));
            Assert.That(_box.GetValue<float>(LayoutContainer.MarginBottomProperty), Is.EqualTo(marginBottom));
        });
    }

    /// <summary>A tab switch refills the log with the newest lines only, so a long round doesn't stall it.</summary>
    [Test]
    public async Task TabSwitchRefillsTheNewestLines()
    {
        await Prepare();

        await Client.WaitAssertion(() =>
        {
            const int perChannel = ChatBox.WgRefillLimit + 50;
            for (var i = 0; i < perChannel; i++)
            {
                Say(ChatChannel.OOC, $"ooc {i}");
                Say(ChatChannel.Local, $"local {i}");
            }

            Assert.That(_log.EntryCount, Is.EqualTo(perChannel * 2), "arriving lines are never dropped");

            foreach (var tab in new[] { Ooc, All, Local })
            {
                _tabs.Select(tab);
                Assert.That(_log.EntryCount, Is.EqualTo(ChatBox.WgRefillLimit));
            }

            Say(ChatChannel.Local, "one more");
            Assert.That(_log.EntryCount, Is.EqualTo(ChatBox.WgRefillLimit + 1));
        });
    }

    [Test]
    public async Task TabsAreEditedAndSaved()
    {
        await Prepare();

        await Client.WaitAssertion(() =>
        {
            var added = _tabs.Add();
            Assert.That(added, Is.EqualTo(4));
            Assert.That(_tabs.Selected, Is.EqualTo(4), "a new tab is selected");
            Assert.That(_tabs.Tabs[4].Channels, Is.EqualTo(ChatChannel.None));

            _tabs.Rename(4, "  Dead|chat=  ");
            _tabs.SetChannels(4, ChatChannel.Dead);
            Assert.That(_tabs.Tabs[4].Name, Is.EqualTo("Deadchat"));

            Assert.That(_tabs.Move(4, -1), Is.EqualTo(3));
            Assert.That(_tabs.Selected, Is.EqualTo(3), "the selection follows a moved tab");
            Assert.That(_tabs.Move(3, 5), Is.EqualTo(3), "a move off the end does nothing");

            var saved = _cfg.GetCVar(WolfgateCVars.ChatTabs);
            Assert.That(saved, Does.EndWith("|Deadchat=Dead|OOC=LOOC,SubtleOOC,OOC,DiscordOOC"));

            // Deleting the selected tab selects its neighbour.
            _tabs.Remove(3);
            Assert.That(_tabs.Tabs, Has.Count.EqualTo(4));
            Assert.That(_tabs.Selected, Is.EqualTo(3));
            Assert.That(_tabs.SelectedTab.Channels, 
                Is.EqualTo(ChatChannel.OOC | ChatChannel.DiscordOOC | ChatChannel.LOOC | ChatChannel.SubtleOOC));

            // The saved value brings the same tabs back.
            saved = _cfg.GetCVar(WolfgateCVars.ChatTabs);
            _tabs.Load(saved);
            Assert.That(_tabs.Tabs.Select(t => t.Name), Is.EqualTo(new[] { "All", "Local", "Radio", "OOC" }));
            Assert.That(_tabs.Tabs[All].Channels, Is.EqualTo(ChatTab.AllChannels));

            // The last tab can't be deleted, and the row is capped.
            _tabs.Remove(0);
            _tabs.Remove(0);
            _tabs.Remove(0);
            _tabs.Remove(0);
            Assert.That(_tabs.Tabs, Has.Count.EqualTo(1));

            for (var i = 0; i < ChatTab.MaxTabs + 3; i++)
            {
                _tabs.Add();
            }

            Assert.That(_tabs.Tabs, Has.Count.EqualTo(ChatTab.MaxTabs));
        });
    }

    [Test]
    public async Task LogPopsOutAndDocks()
    {
        await Prepare();
        await RunTicks(3);

        var body = _box.ChatInput.Parent!;
        var minSize = _box.MinSize;
        var marginBottom = _box.GetValue<float>(LayoutContainer.MarginBottomProperty);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_box.WgTabBar.PopoutButton.Visible);
            Say(ChatChannel.OOC, "before");
        });

        await ClickControl(_box.WgTabBar.PopoutButton);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_box.WgLogPoppedOut);
            var window = _popout.Window;
            Assert.That(window, Is.Not.Null);
            Assert.That(_box.WgTabBar.Parent, Is.EqualTo(window!.Body));
            Assert.That(_log.Parent, Is.EqualTo(window.Body));
            Assert.That(_box.ChatInput.Parent, Is.EqualTo(body), "the input line stays in the game window");

            // The popped-out log still fills and still follows the tabs.
            Say(ChatChannel.OOC, "after");
            Assert.That(_chat.History.Select(h => h.Msg.Message), Is.SupersetOf(new[] { "before", "after" }));
            Assert.That(_log.EntryCount, Is.EqualTo(_chat.History.Count));
            _tabs.Select(Radio);
            Assert.That(_log.EntryCount, Is.Zero);
            _tabs.Select(All);
        });

        await RunTicks(3);

        await Client.WaitAssertion(() =>
        {
            if (_box is ResizableChatBox)
            {
                Assert.That(_box.MinSize.Y, Is.Zero);
                Assert.That(_box.Size.Y, Is.LessThan(80), "the floating chat box shrinks to its input line");
                Assert.That(_box.Size.Y, Is.GreaterThan(10));
            }
            else
            {
                Assert.That(body.ChildCount, Is.EqualTo(2), "a docked chat box shows a notice above the input line");
            }
        });

        await ClickControl(_box.WgTabBar.PopoutButton);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_box.WgLogPoppedOut, Is.False);
            Assert.That(_popout.Window, Is.Null);
            Assert.That(body.Children.ToArray(), Is.EqualTo(new Control[] { _box.WgTabBar, _log, _box.ChatInput }));
            Assert.That(_box.MinSize, Is.EqualTo(minSize));
            Assert.That(_box.GetValue<float>(LayoutContainer.MarginBottomProperty), Is.EqualTo(marginBottom));

            // The server may send its own lines while the log is out; the docked log shows the whole history.
            Assert.That(_chat.History.Select(h => h.Msg.Message), Is.SupersetOf(new[] { "before", "after" }));
            Assert.That(_log.EntryCount, Is.EqualTo(_chat.History.Count));
        });
    }

    /// <summary>
    /// A change of screen takes the chat box out of the tree and puts another in. The log window stays open for
    /// it, and closes if none comes.
    /// </summary>
    [Test]
    public async Task LogWindowOutlivesAScreenChange()
    {
        await Prepare();
        await RunTicks(3);

        var parent = _box.Parent!;
        var position = _box.GetPositionInParent();
        ChatLogWindow? window = null;

        try
        {
            await Client.WaitAssertion(() =>
            {
                _popout.Toggle(_box);
                window = _popout.Window;

                parent.RemoveChild(_box);
                Assert.That(_box.WgLogPoppedOut, Is.False, "a chat box leaving the tree takes its log with it");
                Assert.That(_log.Parent, Is.EqualTo(_box.ChatInput.Parent));
                Assert.That(_popout.Window, Is.EqualTo(window), "the window waits for the next chat box");

                parent.AddChild(_box);
                _box.SetPositionInParent(position);
            });

            await RunTicks(3);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_box.WgLogPoppedOut, "the log goes back out once the chat box is back");
                Assert.That(_popout.Window, Is.EqualTo(window));
                Assert.That(_log.Parent, Is.EqualTo(window!.Body));

                parent.RemoveChild(_box);
            });

            await RunTicks(20);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_popout.Window, Is.Null, "with no chat box the window closes");
                Assert.That(window!.Body.ChildCount, Is.Zero);

                parent.AddChild(_box);
                _box.SetPositionInParent(position);
            });

            await RunTicks(3);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_box.WgLogPoppedOut, "the log pops out again in a new window");
                Assert.That(_popout.Window, Is.Not.Null);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (_box.Parent == null)
                {
                    parent.AddChild(_box);
                    _box.SetPositionInParent(position);
                }
            });
        }
    }

    /// <summary>
    /// A line whose markup does not parse stays in the history, so it must not throw: the refill a chat box runs as it
    /// enters the tree would stop there and leave the input line outside the tree, where it takes no text.
    /// </summary>
    [Test]
    public async Task ALineWithBrokenMarkupDoesNotBreakTheChatBox()
    {
        await Prepare();

        ChatBox? plain = null;
        try
        {
            await Client.WaitAssertion(() =>
            {
                Say(ChatChannel.Radio, "before");
                Assert.DoesNotThrow(() => Say(ChatChannel.Radio, "plain [bracket"));
                Assert.DoesNotThrow(() => Say(ChatChannel.Radio, "[color=red]red [bracket[/color]"));
                Say(ChatChannel.Radio, "after");
                Assert.That(_log.EntryCount, Is.EqualTo(4), "the broken lines are shown like any other");
                Assert.That(_log.GetMessage(1).ToString(), Does.Contain("plain [bracket"));
                Assert.That(_log.GetMessage(2).ToString(), Does.Contain("bracket"));

                Assert.DoesNotThrow(() => _tabs.Select(Radio), "a tab switch refills past the broken lines");
                Assert.That(_log.EntryCount, Is.EqualTo(4));

                plain = new ChatBox { SetSize = new Vector2(400, 300) };
                Assert.DoesNotThrow(() => _ui.WindowRoot.AddChild(plain));
                Assert.That(plain.FindControl<OutputPanel>("Contents").EntryCount, Is.EqualTo(4));
                Assert.That(plain.ChatInput.Input.IsInsideTree, "the input line must enter the tree to take text");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (plain == null)
                    return;

                plain.Orphan();
                _chat.UnregisterChat(plain);
            });
        }
    }

    /// <summary>
    /// The game screen is added to the tree before its controllers set it up: the world view gets its size after that. A chat box
    /// that threw while entering the tree left a black view with the HUD collapsed in the middle of the window.
    /// </summary>
    [Test]
    public async Task ALineWithBrokenMarkupDoesNotBreakLoadingTheGameScreen()
    {
        await Prepare();

        var layout = _cfg.GetCVar(CCVars.UILayout);
        try
        {
            await Client.WaitAssertion(() =>
            {
                Say(ChatChannel.OOC, "plain [bracket");

                foreach (var next in new[] { "Separated", "Default" })
                {
                    _cfg.SetCVar(CCVars.UILayout, next);

                    var screen = (InGameScreen) _ui.ActiveScreen!;
                    Assert.That(screen.GetType().Name, Does.StartWith(next), "the layout change loaded its screen");
                    Assert.That(screen.HorizontalAlignment, Is.EqualTo(Control.HAlignment.Stretch), $"{next}: the screen fills the window");
                    Assert.That(screen.VerticalAlignment, Is.EqualTo(Control.VAlignment.Stretch));
                    Assert.That(Descendants(screen).Where(control => !control.IsInsideTree), Is.Empty,
                        $"{next}: every HUD control entered the tree");
                    var view = screen.GetWidget<MainViewport>()!.Viewport;
                    Assert.That(Client.ResolveDependency<Robust.Client.Graphics.IEyeManager>().MainViewport, Is.SameAs(view),
                        $"{next}: the screen finished loading, so the world view is the one drawn to");
                    Assert.That(view.ViewportSize.X * view.ViewportSize.Y, Is.GreaterThan(0), $"{next}: the world view has a size");
                    Assert.That(screen.ChatBox.ChatInput.Input.IsInsideTree, $"{next}: the chat input takes text");
                    Assert.That(screen.ChatBox.FindControl<OutputPanel>("Contents").EntryCount, Is.EqualTo(1));
                }
            });
        }
        finally
        {
            await Client.WaitPost(() => _cfg.SetCVar(CCVars.UILayout, layout));
        }
    }

    /// <summary>
    /// The server names the channel of a radio line, and its speaker only when that is a machine. A tab can show single
    /// radio channels, and a muted speaker's lines leave every tab until it is unmuted.
    /// </summary>
    [Test]
    public async Task RadioChannelsAndMutedSpeakersFilterTheLog()
    {
        await Prepare();
        await Client.WaitPost(() => _cfg.SetCVar(WGChatTabsCVars.MutedSpeakers, string.Empty));

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<ActiveRadioComponent>(SPlayer).Channels.UnionWith(new ProtoId<RadioChannelPrototype>[] { Common, Traffic });
            SEntMan.EnsureComponent<IntrinsicRadioReceiverComponent>(SPlayer);
            SEntMan.EnsureComponent<TelecomExemptComponent>(SPlayer);

            var watch = SEntMan.SpawnAttachedTo(null, SEntMan.GetCoordinates(PlayerCoords));
            Server.System<MetaDataSystem>().SetEntityName(watch, "Test \"Watch\"");
            SEntMan.EnsureComponent<TelecomExemptComponent>(watch);

            var radio = Server.System<RadioSystem>();
            radio.SendRadioMessage(watch, "storm ahead", Common, watch);
            radio.SendRadioMessage(SPlayer, "copy that", Common, SPlayer);
            radio.SendRadioMessage(SPlayer, "undocking", Traffic, SPlayer);
        });
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            var lines = _chat.History.Select(h => h.Msg).Where(msg => msg.Channel == ChatChannel.Radio).ToList();
            Assert.That(lines.Select(msg => msg.WgRadioChannel), Is.EqualTo(new[] { "Common", "Common", "Traffic" }));
            Assert.That(lines.Select(msg => msg.WgAnnouncer), Is.EqualTo(new[] { "Test \"Watch\"", null, null }), "Only a machine can be muted.");
            Assert.That(lines[0].WrappedMessage, Does.Contain($"[{WGMuteSpeakerTag.TagName}="));
            Assert.That(lines[1].WrappedMessage, Does.Not.Contain(WGMuteSpeakerTag.TagName));

            _tabs.Select(Radio);
            Assert.That(_log.EntryCount, Is.EqualTo(3));

            _tabs.SetRadio(Radio, new HashSet<string> { "Traffic" });
            Assert.That(_log.EntryCount, Is.EqualTo(1), "The tab shows the picked channel only.");
            Assert.That(_cfg.GetCVar(WolfgateCVars.ChatTabs), Does.Contain("Radio=Radio,~,~Traffic"));

            _tabs.SetRadio(Radio, null);
            _tabs.Mute("Test \"Watch\"");
            Assert.That(_log.EntryCount, Is.EqualTo(2), "The muted speaker's line is gone.");
            Assert.That(new WGMutedSpeakersPanel().Rows.ChildCount, Is.EqualTo(1), "The list has the speaker, to undo it.");

            // Someone who takes the muted name is still heard.
            _chat.ProcessChatMessage(new ChatMessage(ChatChannel.Radio, "me", "me", NetEntity.Invalid, null) { WgRadioChannel = "Common" }, speechBubble: false);
            Assert.That(_log.EntryCount, Is.EqualTo(3));

            _tabs.Unmute("Test \"Watch\"");
            Assert.That(_log.EntryCount, Is.EqualTo(4), "Unmuted, the old line is back.");
            Assert.That(_cfg.GetCVar(WGChatTabsCVars.MutedSpeakers), Is.Empty);
        });
    }

    /// <summary>
    /// A muted speaker's radio line makes no radio noise, on a radio in the listener's body or on their headset. Anyone
    /// else on the channel is still heard, and so is the speaker once unmuted.
    /// </summary>
    [Test]
    public async Task MutedSpeakersMakeNoRadioNoise([Values] bool headset)
    {
        const string name = "Test \"Watch\"";
        await Prepare();
        var noise = true;
        await Client.WaitPost(() =>
        {
            noise = _cfg.GetCVar(MonoCVars.RadioNoiseEnabled);
            _cfg.SetCVar(MonoCVars.RadioNoiseEnabled, true);
            _cfg.SetCVar(WGChatTabsCVars.MutedSpeakers, string.Empty);
            _tabs.Unmute(name);
        });

        EntityUid watch = default;
        await Server.WaitPost(() =>
        {
            var radio = SPlayer;
            if (headset)
            {
                radio = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(SPlayer, default));
                SEntMan.EnsureComponent<HeadsetComponent>(radio);
            }
            else
            {
                SEntMan.EnsureComponent<IntrinsicRadioReceiverComponent>(SPlayer);
            }

            SEntMan.EnsureComponent<ActiveRadioComponent>(radio).Channels.Add(Common);
            SEntMan.EnsureComponent<TelecomExemptComponent>(SPlayer);

            watch = SEntMan.SpawnAttachedTo(null, SEntMan.GetCoordinates(PlayerCoords));
            Server.System<MetaDataSystem>().SetEntityName(watch, name);
            SEntMan.EnsureComponent<TelecomExemptComponent>(watch);
        });
        await RunTicks(10);

        async Task<int> NoisesFrom(EntityUid speaker, string text)
        {
            await Client.WaitPost(() =>
            {
                foreach (var old in Noises())
                {
                    CEntMan.DeleteEntity(old);
                }
            });
            await Server.WaitPost(() => Server.System<RadioSystem>().SendRadioMessage(speaker, text, Common, speaker));
            await RunTicks(10);
            var count = 0;
            await Client.WaitPost(() =>
            {
                Assert.That(_chat.History.Any(h => h.Msg.Channel == ChatChannel.Radio && h.Msg.Message.Contains(text)), Is.True, $"\"{text}\" never arrived.");
                count = Noises().Count;
            });
            return count;
        }

        try
        {
            Assert.That(await NoisesFrom(watch, "storm ahead"), Is.EqualTo(1), "An automated line makes the noise.");

            await Client.WaitPost(() => _tabs.Mute(name));
            Assert.That(await NoisesFrom(watch, "storm closer"), Is.Zero, "The muted speaker still made the noise.");
            Assert.That(await NoisesFrom(SPlayer, "copy that"), Is.EqualTo(1), "Muting one speaker silenced another.");

            await Client.WaitPost(() => _tabs.Unmute(name));
            Assert.That(await NoisesFrom(watch, "storm passed"), Is.EqualTo(1), "Unmuted, the speaker is still silent.");
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                _tabs.Unmute(name);
                _cfg.SetCVar(MonoCVars.RadioNoiseEnabled, noise);
            });
        }
    }

    /// <summary>The Common channel's radio noises playing on the client.</summary>
    private List<EntityUid> Noises()
    {
        var found = new List<EntityUid>();
        var query = CEntMan.AllEntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out var uid, out var audio))
        {
            if (audio.FileName == "/Audio/_Crescent/Radio/radio_broadband.ogg")
                found.Add(uid);
        }

        return found;
    }

    /// <summary>
    /// The filter popup and the tabs keep counting radio lines the selected tab leaves out, and drop a muted speaker's.
    /// </summary>
    [Test]
    public async Task UnreadRadioFollowsPickedChannelsAndMutes()
    {
        await Prepare();

        await Client.WaitAssertion(() =>
        {
            const string watch = "Watch [wgmute=";
            int? popup = null;
            void OnCount(ChatChannel channel, int? count)
            {
                if (channel == ChatChannel.Radio)
                    popup = count;
            }

            ChatMessage Hear(string? announcer)
            {
                var text = FormattedMessage.EscapeText(announcer ?? "Someone") + " says hello";
                var msg = new ChatMessage(ChatChannel.Radio, text, text, NetEntity.Invalid, null) { WgRadioChannel = "Common", WgAnnouncer = announcer };
                _chat.ProcessChatMessage(msg, speechBubble: false);
                return msg;
            }

            _chat.UnreadMessageCountsUpdated += OnCount;
            try
            {
                _tabs.Select(Radio);
                _tabs.SetRadio(Radio, new HashSet<string> { "Traffic" });

                Assert.That(Hear(watch).WrappedMessage, Does.Contain($" [{WGMuteSpeakerTag.TagName}=\""), "The same text in a name is no button.");
                Hear(null);
                Assert.That(popup, Is.EqualTo(2));

                _tabs.Select(Local);
                _tabs.Select(Radio);
                Assert.That(popup, Is.EqualTo(2), "The tab still doesn't show them.");
                Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.EqualTo(2));

                _tabs.Mute(watch);
                Assert.That(popup, Is.EqualTo(1));
                Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.EqualTo(1), "Only the muted speaker's line stops counting.");

                _tabs.Unmute(watch);
                Assert.That(popup, Is.EqualTo(1), "A line muted away stays read.");
                Assert.That(_tabs.Unread(_tabs.Tabs[All]), Is.EqualTo(1), "The tab and the filter popup disagree.");
            }
            finally
            {
                _chat.UnreadMessageCountsUpdated -= OnCount;
                _tabs.Unmute(watch);
            }
        });
    }

    /// <summary>A chat box that isn't the floating one (lobby, separated layout) keeps its size and shows a notice.</summary>
    [Test]
    public async Task DockedChatBoxShowsANotice()
    {
        await Prepare();

        ChatBox? plain = null;
        try
        {
            await Client.WaitAssertion(() =>
            {
                Say(ChatChannel.OOC, "earlier");

                plain = new ChatBox { SetSize = new Vector2(400, 300) };
                _ui.WindowRoot.AddChild(plain);

                var log = plain.FindControl<OutputPanel>("Contents");
                var body = plain.ChatInput.Parent!;
                Assert.That(log.EntryCount, Is.EqualTo(1), "a chat box entering the tree fills from the history");
                Assert.That(body.ChildCount, Is.EqualTo(3));

                _popout.Toggle(plain);
                Assert.That(plain.WgLogPoppedOut);
                Assert.That(body.ChildCount, Is.EqualTo(2));
                Assert.That(body.GetChild(1), Is.EqualTo(plain.ChatInput));
                Assert.That(plain.MinSize.Y, Is.GreaterThan(0));

                // Popping out another chat box docks the first.
                _popout.Toggle(_box);
                Assert.That(plain.WgLogPoppedOut, Is.False);
                Assert.That(_box.WgLogPoppedOut);
                Assert.That(body.Children.ToArray(), Is.EqualTo(new Control[] { plain.WgTabBar, log, plain.ChatInput }));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (plain == null)
                    return;

                plain.Orphan();
                _chat.UnregisterChat(plain);
            });
        }
    }
}
