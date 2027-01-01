#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CharacterPreview;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.TitleScreen;
using Content.Client.Lobby.UI;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.TitleScreen;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using ServerTitleScreen = Content.Server._WG.TitleScreen.WGTitleScreenSystem;

namespace Content.IntegrationTests.Tests._WG.TitleScreen;

/// <summary>A connected client hears the shift status for its window title, and the lobby lists test merges.</summary>
[TestFixture]
public sealed class WGTitleScreenTest
{
    /// <summary>A client that connects hears the round, player count and DEFCON, and an unstamped build has no test merges.</summary>
    [Test]
    public async Task ClientGetsStatus()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        await pair.RunTicksSync(10);

        var expected = default((int Round, int Players, int? Defcon));
        await server.WaitPost(() => expected = server.System<ServerTitleScreen>().Current());

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGTitleScreenSystem>();
            Assert.That(system.Status, Is.Not.Null, "the client was never sent the shift status");
            Assert.That(system.Status!.PlayerCount, Is.EqualTo(expected.Players));
            Assert.That(system.Status.PlayerCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(system.Status.RoundId, Is.EqualTo(expected.Round));
            // The test build ships no test merge stamp.
            Assert.That(system.TestMerges, Is.Empty);
            Assert.That(ServerTitleScreen.TestMerges(), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The panel lists each merge with its two icon buttons, and sits under the menu page from the menu's left edge to a
    /// little past its right one, clear of the character.
    /// </summary>
    [Test]
    public async Task TestMergePanelListsMerges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGTitleScreenSystem>();
            var screen = (LobbyGui) ui.ActiveScreen!;
            // A pooled client may come back still in character setup, which hides the menu column.
            screen.SwitchState(LobbyGui.LobbyGuiState.Default);
            Assert.That(screen.TestMerges.Visible, Is.False, "no test merges, no panel");

            system.SetTestMerges(new List<WGTestMergeEntry>
            {
                new(1067, "The Pocket Worlds, a very long title that cannot fit in the menu column at all",
                    "author", "https://github.com/VanguardControl/Wolfgate/pull/1067", "## How to test\nJoin the lobby."),
                new(9, "No description", "author", "https://example.com/pull/9"),
            });
            var viewport = Layout(screen, new Vector2(1280, 720));

            var panel = screen.TestMerges;
            Assert.That(panel.VisibleInTree, Is.True);
            var labels = Descendants(panel).OfType<Label>().Select(label => label.Text).ToList();
            // The row shows the title alone, with no tooltip; the number is in the description window.
            Assert.That(labels, Has.Some.StartsWith("The Pocket Worlds"));
            Assert.That(labels, Does.Contain("No description"));
            Assert.That(labels, Has.None.StartsWith("#"));
            Assert.That(Descendants(panel).OfType<WGMarqueeLabel>().All(m => m.ToolTip == null), Is.True);
            // Every row has its description button, and a GitHub one only for a GitHub link; both are icons alone.
            var buttons = Descendants(panel).OfType<Button>().ToList();
            Assert.That(buttons.Count(b => b.Name == WGTestMergePanel.GitHubButton && b.VisibleInTree), Is.EqualTo(1));
            Assert.That(buttons.Count(b => b.Name == WGTestMergePanel.DescriptionButton && b.VisibleInTree), Is.EqualTo(2));
            Assert.That(buttons.All(b => string.IsNullOrEmpty(b.Text) && !string.IsNullOrEmpty(b.ToolTip)), Is.True);

            // Notes cut off by the size limit say so, even when what the build kept is only blank space.
            var cut = Loc.GetString("wg-title-screen-test-merge-notes-cut");
            Assert.That(WGTestMergePanel.Notes(new WGTestMergeEntry(1, "t", "a", "u", "   ", Truncated: true)), Does.Contain(cut));
            Assert.That(WGTestMergePanel.Notes(new WGTestMergeEntry(1, "t", "a", "u", "Intro only.", Truncated: true)),
                Does.Contain(cut));
            Assert.That(WGTestMergePanel.Notes(new WGTestMergeEntry(1, "t", "a", "u", "Intro only.")),
                Does.Contain(Loc.GetString("wg-title-screen-test-merge-no-test-notes")));
            Assert.That(Descendants(panel).OfType<WGChevron>().Count(), Is.EqualTo(2));

            // A long title is cut to the row, not allowed to widen the panel.
            var marquee = Descendants(panel).OfType<WGMarqueeLabel>().First();
            Assert.That(marquee.Width, Is.LessThan(panel.Width));
            var button = Descendants(panel).OfType<Button>().First();
            Assert.That(marquee.GlobalPosition.X + marquee.Width, Is.LessThanOrEqualTo(button.GlobalPosition.X + 1),
                "the title stops short of its buttons");
            Assert.That(button.GlobalPosition.X + button.Width, Is.LessThanOrEqualTo(panel.GlobalPosition.X + panel.Width + 1));

            // Nothing in a row takes the pointer from it, or it would neither light up nor sound. Its title scrolls at once.
            var row = Descendants(panel).OfType<ContainerButton>().First(b => b is not Button);
            Assert.That(Descendants(row).All(c => c.MouseFilter == Control.MouseFilterMode.Ignore), Is.True);
            Assert.That(marquee.Row, Is.SameAs(row));
            marquee.Advance(0.05f, true);
            Assert.That(marquee.Offset, Is.GreaterThan(0f), "no wait before the first scroll");
            marquee.Advance(10f, false);
            Assert.That(marquee.Offset, Is.Zero);

            // Opened, the row shows the title in full over several lines, which must not squeeze its buttons.
            var fullTitle = Descendants(panel).OfType<RichTextLabel>().First();
            var pairOfButtons = buttons.Take(2).ToList();
            var widths = pairOfButtons.Select(b => b.Width).ToList();
            var oneLine = marquee.Height;
            marquee.Visible = false;
            fullTitle.Visible = true;
            Invalidate(fullTitle);
            Layout(screen, new Vector2(1280, 720));
            Assert.That(fullTitle.Height, Is.GreaterThan(oneLine), "the title wraps");
            Assert.That(pairOfButtons.Select(b => b.Width), Is.EqualTo(widths).Within(0.5f));
            Assert.That(pairOfButtons.All(b => b.Width >= 24f), Is.True, "the icons have room");
            Assert.That(fullTitle.GlobalPosition.X + fullTitle.Width, Is.LessThanOrEqualTo(button.GlobalPosition.X + 1));
            marquee.Visible = true;
            fullTitle.Visible = false;
            Invalidate(fullTitle);
            Layout(screen, new Vector2(1280, 720));

            var page = Descendants(screen).Single(control => control.Name == "LobbyMenuPage");
            var menu = Descendants(screen).Single(control => control.Name == "LobbyMenu");
            Assert.That(panel.GlobalPosition.Y, Is.GreaterThanOrEqualTo(page.GlobalPosition.Y + page.Height - 1));
            Assert.That(panel.GlobalPosition.Y + panel.Height, Is.LessThanOrEqualTo(viewport.Y + 1));

            // The housing holds the title and menu but not the crews or test merges, which share its left edge; the neon
            // rule stays under the title rather than on the housing's edge.
            var housing = Descendants(screen).OfType<PanelContainer>().Single(control => control.Name == "LobbyHousing");
            Assert.That(panel.GlobalPosition.X, Is.EqualTo(housing.GlobalPosition.X).Within(1f));
            Assert.That(panel.GlobalPosition.X + panel.Width,
                Is.InRange(menu.GlobalPosition.X + menu.Width - 1, menu.GlobalPosition.X + menu.Width + LobbyGui.TestMergeReach + 1));
            if (panel.Width > menu.Width)
            {
                Assert.That(panel.GlobalPosition.X + panel.Width, Is.LessThanOrEqualTo(screen.CharacterPreview.GlobalPosition.X),
                    "the panel stops short of the character");
            }
            var housed = Descendants(housing).ToList();
            Assert.That(housed, Does.Contain(screen.ServerName).And.Contain(screen.TitleWordmark)
                .And.Contain(screen.ReadyButton).And.Contain(screen.LeaveButton));
            Assert.That(housed, Does.Not.Contain(panel));
            Assert.That(housed.Any(control => control.Name == "ActiveCrews"), Is.False);
            Assert.That(panel.Width, Is.GreaterThan(housing.Width), "the test merges sit wider than the menu");
            Assert.That(housed, Does.Contain(screen.MenuGlow), "the menu's light sits in its housing, behind the entries");
            Assert.That(screen.MenuGlow.StrengthOf(screen.LeaveButton), Is.Zero, "nothing glows without the pointer on it");
            // The round start countdown sits above the character preview, centred on it, outside the menu.
            var hero = Descendants(screen).Single(control => control.Name == "CharacterHero");
            Assert.That(Descendants(hero), Does.Contain(screen.StartTime));
            Assert.That(housed, Does.Not.Contain(screen.StartTime));
            Assert.That(screen.StartTime.GlobalPosition.Y + screen.StartTime.Height,
                Is.LessThanOrEqualTo(screen.CharacterPreview.GlobalPosition.Y + 1));
            var countdownCentre = screen.StartTime.GlobalPosition.X + screen.StartTime.Width / 2;
            var previewCentre = screen.CharacterPreview.GlobalPosition.X + screen.CharacterPreview.Width / 2;
            Assert.That(countdownCentre, Is.EqualTo(previewCentre).Within(2f));

            // On a window too narrow for the character column, the countdown shows in the menu instead.
            var countdown = screen.StartTime.Text;
            screen.StartTime.Text = "Starts In 1:00";
            hero.Visible = false;
            screen.SyncCountdown();
            Assert.That(screen.MenuStartTime.Visible, Is.True);
            Assert.That(screen.MenuStartTime.Text, Is.EqualTo("Starts In 1:00"));
            hero.Visible = true;
            screen.SyncCountdown();
            Assert.That(screen.MenuStartTime.Visible, Is.False, "only one countdown shows at a time");
            screen.StartTime.Text = countdown;
            screen.SyncCountdown();

            // Whichever title shows, the pixel wordmark or the text, sits centred over the rule and above it.
            Control title = screen.TitleWordmark.Showing ? screen.TitleWordmark : screen.ServerName;
            var titleCentre = title.GlobalPosition.X + title.Width / 2;
            var ruleCentre = screen.TitleRule.GlobalPosition.X + screen.TitleRule.Width / 2;
            Assert.That(titleCentre, Is.EqualTo(ruleCentre).Within(2f), "the title is centred over its rule");
            Assert.That(title.Width, Is.LessThan(screen.TitleRule.Width), "the title takes its own width, not the rule's");
            Assert.That(screen.TitleRule.GlobalPosition.Y, Is.GreaterThanOrEqualTo(title.GlobalPosition.Y + title.Height - 1));

            // The wordmark stands in for Wolfgate's own name on a skin with the art, and only one title shows at once.
            var shownTitle = screen.TitleWordmark.Title;
            screen.SetTitle("Wolfgate");
            Assert.That(screen.TitleWordmark.Showing, Is.EqualTo(screen.TitleWordmark.HasArt));
            Assert.That(screen.ServerName.Visible, Is.EqualTo(!screen.TitleWordmark.HasArt));
            screen.SetTitle("Wolfgate [Test]");
            Assert.That(screen.TitleWordmark.Showing, Is.False, "another name keeps the text title");
            Assert.That(screen.ServerName.Visible, Is.True);
            screen.SetTitle(shownTitle);

            // Each letter of the wordmark answers a click on its own.
            var pressed = new List<int>();
            Action<int> listen = pressed.Add;
            screen.TitleWordmark.OnLetterPressed += listen;
            for (var i = 0; i < WGWordmarkLetters.Count; i++)
                screen.TitleWordmark.Press(i);
            screen.TitleWordmark.OnLetterPressed -= listen;
            Assert.That(pressed, Is.EqualTo(Enumerable.Range(0, WGWordmarkLetters.Count)));

            // This visit has a reaction of its own from the pool; the panel's choice takes over, then gives it back.
            var picked = screen.TitleWordmark.Reaction;
            Assert.That(picked, Is.Not.Null);
            Assert.That(system.LetterSettings.Pool, Does.Contain(picked!.Value));
            var forced = picked == WGLetterReaction.Relay ? WGLetterReaction.Hop : WGLetterReaction.Relay;
            system.SetLetterSettings(new WGLetterSettings { Click = forced });
            Assert.That(screen.TitleWordmark.Reaction, Is.EqualTo(forced));
            system.SetLetterSettings(new WGLetterSettings());
            Assert.That(screen.TitleWordmark.Reaction, Is.EqualTo(picked));
            Assert.That(screen.WordmarkOverlay.Wordmark, Is.SameAs(screen.TitleWordmark));

            // The panel's live clicks play until the player clicks a letter of their own.
            if (screen.TitleWordmark.HasArt)
            {
                screen.SetTitle("Wolfgate");
                screen.TitleWordmark.PressFromPanel(WGLetterReaction.DeadTube, 3);
                screen.TitleWordmark.PressFromPanel(WGLetterReaction.DeadTube, 4);
                screen.TitleWordmark.Advance(2f);
                Assert.That(screen.TitleWordmark.Playing, Is.EqualTo(WGLetterReaction.DeadTube), "it stays a while after the last click");
                screen.TitleWordmark.Press(0);
                Assert.That(screen.TitleWordmark.Playing, Is.Null);
                screen.SetTitle(shownTitle);
            }

            // With room to spare, the panel runs its full reach past the menu column.
            Layout(screen, new Vector2(1920, 1080));
            Assert.That(panel.GlobalPosition.X, Is.EqualTo(housing.GlobalPosition.X).Within(1f));
            Assert.That(panel.GlobalPosition.X + panel.Width,
                Is.EqualTo(menu.GlobalPosition.X + menu.Width + LobbyGui.TestMergeReach).Within(1f));

            panel.Suppressed = true;
            Assert.That(panel.Visible, Is.False);
            panel.Suppressed = false;
            system.SetTestMerges(new List<WGTestMergeEntry>());
            Assert.That(panel.Visible, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The round start countdown is bright, larger than the name under the character and on a dark backing.</summary>
    [Test]
    public async Task CountdownStandsOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var original = client.CfgMan.GetCVar(WolfgateCVars.UiStyle);

        foreach (var skin in WolfgateSkins.All)
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.UiStyle, skin.Id));
            await pair.RunTicksSync(2);
            await client.WaitAssertion(() =>
            {
                var screen = (LobbyGui) ui.ActiveScreen!;
                screen.SwitchState(LobbyGui.LobbyGuiState.Default);
                foreach (var label in new[] { screen.StartTime, screen.MenuStartTime })
                {
                    Assert.That(label.TryGetStyleProperty(Label.StylePropertyFontColor, out Color color), Is.True);
                    Assert.That(color, Is.EqualTo(skin.Text), $"{label.Name} on {skin.Id} uses the bright text colour");
                    Assert.That(label.TryGetStyleProperty(Label.StylePropertyFont, out Font? font), Is.True);
                    Assert.That(font!.GetLineHeight(1f), Is.GreaterThanOrEqualTo(25), $"{label.Name} on {skin.Id} is large");
                }

                Assert.That(screen.StartTime.Parent, Is.TypeOf<WGSoftShadow>());
                Assert.That(((WGSoftShadow) screen.StartTime.Parent!).Strength, Is.GreaterThanOrEqualTo(0.8f));
            });
        }

        await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.UiStyle, original));
        await pair.CleanReturnAsync();
    }
    /// <summary>The panel's neon settings reach clients clamped to their ranges, and a forced effect reaches them too.</summary>
    [Test]
    public async Task NeonRuleFollowsThePanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var played = new List<WGNeonEffect>();
        Action<WGNeonEffect> listen = played.Add;

        await client.WaitPost(() => client.System<WGTitleScreenSystem>().NeonTriggered += listen);
        await server.WaitPost(() =>
        {
            var neon = server.System<Content.Server._WG.TitleScreen.WGNeonRuleSystem>();
            neon.Apply(new WGNeonSettings
            {
                DriftSeconds = 1000f,
                RandomRate = -2f,
                Enabled = new HashSet<WGNeonEffect> { WGNeonEffect.Sweep },
            });
            neon.Trigger(WGNeonEffect.Ticks);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var settings = client.System<WGTitleScreenSystem>().NeonSettings;
            Assert.That(settings.DriftSeconds, Is.EqualTo(WGNeonTimings.MaxDriftSeconds));
            Assert.That(settings.RandomRate, Is.Zero);
            Assert.That(settings.Enabled, Is.EquivalentTo(new[] { WGNeonEffect.Sweep }));
            Assert.That(played, Is.EqualTo(new[] { WGNeonEffect.Ticks }));
        });

        // Back to the defaults, so the next test on this pair sees them.
        await client.WaitPost(() => client.System<WGTitleScreenSystem>().NeonTriggered -= listen);
        await server.WaitPost(() => server.System<Content.Server._WG.TitleScreen.WGNeonRuleSystem>().Apply(new WGNeonSettings()));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>The panel's letter settings reach clients, its rate clamped, and so does a reaction played for everyone.</summary>
    [Test]
    public async Task LettersFollowThePanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var played = new List<WGLetterReaction>();
        Action<WGLetterReaction> listen = played.Add;
        var clicked = new List<(WGLetterReaction, int)>();
        Action<WGLetterReaction, int> hear = (reaction, letter) => clicked.Add((reaction, letter));

        await client.WaitPost(() =>
        {
            client.System<WGTitleScreenSystem>().LetterTriggered += listen;
            client.System<WGTitleScreenSystem>().LetterPressed += hear;
        });
        await server.WaitPost(() =>
        {
            var letters = server.System<Content.Server._WG.TitleScreen.WGLetterSystem>();
            letters.Apply(new WGLetterSettings
            {
                Pool = new HashSet<WGLetterReaction> { WGLetterReaction.Hop, WGLetterReaction.Sparks },
                Click = WGLetterReaction.GagEach,
                IdleRate = 50f,
            });
            letters.Trigger(WGLetterReaction.SplitFlap);
            for (var i = 0; i < Content.Server._WG.TitleScreen.WGLetterSystem.PressesPerSecond; i++)
                Assert.That(letters.Press(WGLetterReaction.Relay, i % WGLetterReactions.Letters), Is.True);
            Assert.That(letters.Press(WGLetterReaction.Relay, 0), Is.False, "clicks past the limit go no further");
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var settings = client.System<WGTitleScreenSystem>().LetterSettings;
            Assert.That(settings.Pool, Is.EquivalentTo(new[] { WGLetterReaction.Hop, WGLetterReaction.Sparks }));
            Assert.That(settings.Click, Is.EqualTo(WGLetterReaction.GagEach));
            Assert.That(settings.IdleRate, Is.EqualTo(WGLetterSettings.MaxIdleRate));
            Assert.That(played, Is.EqualTo(new[] { WGLetterReaction.SplitFlap }));
            Assert.That(clicked, Has.Count.EqualTo(Content.Server._WG.TitleScreen.WGLetterSystem.PressesPerSecond));
            Assert.That(clicked[3], Is.EqualTo((WGLetterReaction.Relay, 3)));
        });

        // Back to the defaults, so the next test on this pair sees them.
        await client.WaitPost(() =>
        {
            client.System<WGTitleScreenSystem>().LetterTriggered -= listen;
            client.System<WGTitleScreenSystem>().LetterPressed -= hear;
        });
        await server.WaitPost(() => server.System<Content.Server._WG.TitleScreen.WGLetterSystem>().Apply(new WGLetterSettings()));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>The description window links only to GitHub and says so when a build carries no description.</summary>
    [Test]
    public async Task DescriptionWindow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var github = new WGTestMergeWindow(new WGTestMergeEntry(1067, "Pocket Worlds", "author",
                "https://github.com/VanguardControl/Wolfgate/pull/1067", "## About\n**Bold** and `code`."));
            Assert.That(Descendants(github).OfType<Button>().Count(b => b.Text == Loc.GetString("wg-title-screen-test-merge-open")),
                Is.EqualTo(1));
            Assert.That(Descendants(github).OfType<RichTextLabel>().Count(), Is.EqualTo(1));

            var elsewhere = new WGTestMergeWindow(new WGTestMergeEntry(9, "Elsewhere", "", "https://example.com/pull/9"));
            Assert.That(Descendants(elsewhere).OfType<Button>().Any(b => b.Text == Loc.GetString("wg-title-screen-test-merge-open")),
                Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lays the lobby out at a size, and again once the test merge panel has taken its width; returns the last size.</summary>
    private static Vector2 Layout(LobbyGui screen, Vector2 size)
    {
        screen.Measure(size);
        screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
        screen.SyncTestMergeWidth();
        // A slightly different size, as a control given the same one again keeps its old layout.
        size -= new Vector2(4, 4);
        screen.Measure(size);
        screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
        return size;
    }

    /// <summary>Drops the kept layout of a control and everything holding it, which the next frame would do in game.</summary>
    private static void Invalidate(Control control)
    {
        for (var current = control; current != null; current = current.Parent)
            current.InvalidateMeasure();
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
