#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.PlayerPanel.Sections;
using Content.Client._WG.Stylesheets;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PlayerPanel;
using Content.Server.Administration.Managers;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.PlayerPanel;

/// <summary>
/// The Player Panel's layout with made-up data: its regions keep their sizes at every window size, in both skins and at
/// three UI scales, nothing reaches out of its place, and what never moves doesn't.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPlayerPanelWindow))]
public sealed class PlayerPanelLayoutTest
{
    private static readonly Vector2[] Sizes = { new(820, 480), new(900, 600), new(1200, 720), new(1600, 900) };
    private static readonly string LongName = new('W', 40);

    [Test]
    public async Task EveryRegionKeepsItsPlace([Values(0.75f, 1f, 1.5f)] float scale)
    {
        await WithPanel(scale, (window, view) =>
        {
            foreach (var skin in WolfgateSkins.All)
            {
                Skin(skin.Id);
                foreach (var size in Sizes)
                {
                    var when = $"{skin.Id} {size}";
                    foreach (var pinned in new[] { 0, 1, 30 })
                    {
                        Pin(pinned);
                        Layout(window, size);
                        Assert.That(window.HeaderBand.Height, Is.EqualTo(84).Within(0.5f), $"{when}: the header with {pinned} pinned tools");
                        Assert.That(window.StatusBar.Height, Is.EqualTo(30).Within(0.5f), $"{when}: the status bar");
                    }

                    Assert.That(window.Players.Width, Is.EqualTo(size.X >= 1100 ? 264 : 224).Within(0.5f), $"{when}: the list");
                    Assert.That(window.Rail.Width, Is.EqualTo(size.X >= 880 ? 148 : 40).Within(0.5f), $"{when}: the tabs");
                    Assert.That(window.Quick.Width, Is.EqualTo(size.X >= 1040 ? 184 : 40).Within(0.5f), $"{when}: the Quick Actions");
                    Assert.That(window.Count.Width, Is.EqualTo(window.Players.Width - 8).Within(1), $"{when}: the count");
                    Assert.That(Inside(window.HeaderBand).OfType<Button>(), Is.Empty, "The header has only the pin and the copy key.");
                    CheckWhole(window.HeaderBand, $"{when} header");
                    CheckWhole(window.Players, $"{when} list");
                    CheckWhole(window.Quick, $"{when} Quick Actions");
                    CheckWhole(window.StatusBar, $"{when} status bar");
                    foreach (var tab in window.TabIds.ToList())
                    {
                        window.OpenTab(tab);
                        Layout(window, size);
                        CheckPage(window, $"{when} {tab}");
                    }
                }
            }
        });
    }

    [Test]
    public async Task StepsFollowTheWindowsWidth()
    {
        await WithPanel(1, (window, view) =>
        {
            foreach (var (width, list, rail, quick) in new[]
                     {
                         (1100, 264, 148, 184), (1099, 224, 148, 184), (1040, 224, 148, 184), (1039, 224, 148, 40),
                         (880, 224, 148, 40), (879, 224, 40, 40), (820, 224, 40, 40),
                     })
            {
                Layout(window, new Vector2(width, 600));
                Assert.That((window.Players.Width, window.Rail.Width, window.Quick.Width), Is.EqualTo(((float) list, (float) rail, (float) quick)), $"at {width}");
            }

            for (var width = 820; width <= 1600; width++)
            {
                Assert.That(WGPlayerPanelSizes.PageAt(width), Is.GreaterThanOrEqualTo(441), $"The page at {width}");
            }

            Assert.That(WGPlayerPanelSizes.PageAt(1200), Is.EqualTo(577));
            Layout(window, new Vector2(820, 480));
            Assert.That(window.Page.Height, Is.GreaterThanOrEqualTo(330));
        });
    }

    [Test]
    public async Task QuickActionsNeverMove()
    {
        await WithPanel(1, (window, view) =>
        {
            var header = Inside(window).OfType<WGHeaderControl>().Single();
            Pin(0);
            Layout(window, Sizes[2]);
            var before = Places(header);
            Assert.That(before, Has.Count.EqualTo(7));
            foreach (var button in header.Actions.Where(button => button.Visible))
            {
                var face = WGPlayerPanelParts.FaceOf(button)!;
                Assert.That(button.Height, Is.EqualTo(28).Within(0.5f));
                Assert.That(button.Width, Is.EqualTo(168).Within(0.5f));
                Assert.That(NaturalWidth(face.Text), Is.LessThanOrEqualTo(face.Text.Width + 0.5f), $"{face.Text.Text} is cut.");
                Assert.That(button.ToolTip, Is.Not.Null.And.Not.Empty);
            }

            var faces = header.Actions.Where(button => button.Visible).Select(button => WGPlayerPanelParts.FaceOf(button)!).ToList();
            Assert.That(faces.Select(face => face.Icon!.GlobalPosition.X).Distinct().Count(), Is.EqualTo(1));
            Assert.That(faces.Select(face => face.Text.GlobalPosition.X).Distinct().Count(), Is.EqualTo(1));

            // Thirty pinned tools scroll under them, long names and dangerous ones among them.
            Pin(30);
            Layout(window, Sizes[2]);
            Assert.That(Places(header), Is.EqualTo(before));
            Assert.That(window.QuickScroll.GlobalPosition.Y, Is.GreaterThan(before.Values.Max(box => box.Bottom)));
            var tools = header.Pinned.Children.OfType<Button>().ToList();
            Assert.That(tools, Has.Count.EqualTo(30));
            Assert.That(header.Pinned.Height, Is.GreaterThan(window.QuickScroll.Height));
            Assert.That(tools[0], Is.TypeOf<Content.Client._WG.UserInterface.Controls.WGWarnButton>(), "A dangerous tool asks first here too.");
            foreach (var tool in tools)
            {
                Assert.That(tool.GlobalPosition.X + tool.Width, Is.LessThanOrEqualTo(window.Quick.GlobalPosition.X + window.Quick.Width));
                Assert.That(tool.ToolTip, Does.StartWith(WGPlayerPanelParts.TextOf(tool)));
            }

            // Unfreeze stands where Freeze stood.
            window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, WGPlayerPanelIds.Header, HeaderData(true)));
            Layout(window, Sizes[2]);
            Assert.That(Places(header).Values, Is.EqualTo(before.Values));

            // As icons, in the smallest window.
            Layout(window, Sizes[0]);
            foreach (var button in header.Actions.Where(button => button.Visible))
            {
                Assert.That(button.Size, Is.EqualTo(new Vector2(28, 28)));
                Assert.That(button.ToolTip, Does.StartWith(WGPlayerPanelParts.TextOf(button)));
                Assert.That(button.GlobalPosition.Y + button.Height, Is.LessThanOrEqualTo(window.Quick.GlobalPosition.Y + window.Quick.Height));
            }

            // An action the server doesn't list leaves no hole.
            view.Sections.Single(section => section.Id == WGPlayerPanelIds.Header).Actions.RemoveAll(action => action.Id == "AHelp");
            window.SetView(view);
            Layout(window, Sizes[2]);
            var left = Places(header).Values.OrderBy(box => box.Top).ToList();
            Assert.That(left, Has.Count.EqualTo(6));
            Assert.That(left[4].Top - left[3].Bottom, Is.EqualTo(2).Within(0.5f));
        });
    }

    [Test]
    public async Task RowsAreAlignedAndStayInside()
    {
        await WithPanel(1, (window, view) =>
        {
            Layout(window, Sizes[2]);
            var filters = Inside(window.Players).OfType<Button>().ToList();
            Assert.That(filters, Has.Count.EqualTo(5));
            Assert.That(filters.Select(button => button.GlobalPosition.Y).Distinct().Count(), Is.EqualTo(1), "The filters fit one row.");
            Assert.That(window.RailRows.Select(row => row.Height), Is.All.EqualTo(30f));
            Assert.That(window.RailRows.Select(row => row.NameLabel.GlobalPosition.X).Distinct().Count(), Is.EqualTo(1));
            Assert.That(window.TabIds, Is.EqualTo(new[] { WGPlayerPanelIds.Overview, WGPlayerPanelIds.Round, WGPlayerPanelIds.Record, WGPlayerPanelIds.Tools }));

            var rows = Inside(window.Players).OfType<WGPlayerPanelListRow>().ToList();
            Assert.That(rows, Has.Count.EqualTo(150));
            Assert.That(rows.Where(row => row.Visible).Select(row => row.Height), Is.All.EqualTo(44f));
            Assert.That(rows.Max(row => row.GlobalPosition.X + row.Width), Is.LessThanOrEqualTo(window.Players.GlobalPosition.X + window.Players.Width));

            var overview = Inside(window).OfType<WGOverviewControl>().Single();
            Assert.That(overview.Account.GlobalPosition.Y, Is.EqualTo(overview.Character.GlobalPosition.Y).Within(0.5f), "Side by side with room.");
            Layout(window, Sizes[1]);
            Assert.That(overview.Character.GlobalPosition.Y, Is.GreaterThanOrEqualTo(overview.Account.GlobalPosition.Y + overview.Account.Height), "Under each other without.");
            Layout(window, Sizes[2]);

            window.OpenTab(WGPlayerPanelIds.Tools);
            Layout(window, Sizes[2]);
            var tools = Inside(window).OfType<WGToolsControl>().Single();
            var shown = tools.ToolRows.Where(row => row.VisibleInTree).ToList();
            Assert.That(shown, Is.Not.Empty);
            Assert.That(shown.Select(row => MathF.Round(row.NameLabel.GlobalPosition.X)).Distinct().Count(), Is.LessThanOrEqualTo(2), "One start for each of the two columns.");
            foreach (var row in shown)
            {
                Assert.That(row.Height, Is.EqualTo(28).Within(0.5f));
                Assert.That(row.Star.GlobalPosition.X + row.Star.Width, Is.LessThanOrEqualTo(row.GlobalPosition.X + row.Width + 0.5f));
            }
        });
    }

    /// <summary>The page keeps its shape while the next player's data is on its way, and rows stay while nothing changed.</summary>
    [Test]
    public async Task ASwitchOfPlayerAndARefreshKeepThePage()
    {
        await WithPanel(1, (window, view) =>
        {
            window.OpenTab(WGPlayerPanelIds.Round);
            Layout(window, Sizes[2]);
            var round = Inside(window).OfType<WGRoundControl>().Single();
            var rows = round.Timeline.Children.ToList();
            window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, WGPlayerPanelIds.Round, new WGPlayerPanelRoundData(Timeline())));
            Assert.That(round.Timeline.Children, Is.EqualTo(rows), "The same data makes no new rows.");
            Assert.That(rows, Has.Count.EqualTo(9), "A caption and the eight newest.");
            Assert.That(round.Logs.ChildCount, Is.EqualTo(4), "A caption and the entries.");
            Assert.That(Inside(round.Timeline).OfType<WGPanelLine>().Select(line => line.Slot.Width).Distinct().Count(), Is.EqualTo(1));
            Assert.That(NaturalWidth(((WGPanelLine) rows[1]).Key), Is.LessThanOrEqualTo(((WGPanelLine) rows[1]).Slot.Width + 0.5f), "A time isn't cut.");

            var height = window.PageContent.Height;
            view = Copy(view, new NetUserId(Guid.NewGuid()));
            window.SetView(view);
            Layout(window, Sizes[2]);
            Assert.That(window.Tab, Is.EqualTo(WGPlayerPanelIds.Round));
            Assert.That(window.PageContent.Height, Is.EqualTo(height).Within(0.5f), "The page keeps its height.");

            window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, WGPlayerPanelIds.Round, new WGPlayerPanelRoundData(new List<WGPlayerPanelTimelineEntry>())));
            Assert.That(round.Logs.ChildCount, Is.EqualTo(1), "The last player's logs are gone with the first data of this one.");
        });
    }

    /// <summary>
    /// The game's own frames lay out only what changed, which the other tests go around. Texts that wrap have to keep their
    /// room there when their tab is left and opened again, and when the server sends it anew.
    /// </summary>
    [Test]
    public async Task TextsKeepTheirRoomWhenATabComesBack()
    {
        await WithPanel(1, async (pair, window, view) =>
        {
            foreach (var size in new[] { new Vector2(1200, 720), new Vector2(1000, 700), new Vector2(820, 480) })
            {
                await pair.Client.WaitPost(() => window.SetSize = size);
                await Check($"{size} opened");
                foreach (var tab in new[] { WGPlayerPanelIds.Round, WGPlayerPanelIds.Record, WGPlayerPanelIds.Tools, WGPlayerPanelIds.Overview })
                {
                    await pair.Client.WaitPost(() => window.OpenTab(tab));
                    await Check($"{size} {tab} opened");
                    await pair.Client.WaitPost(Reload);
                    await Check($"{size} {tab} reloaded");
                }
            }

            return;

            // What the refresh key and a tab's press bring from the server: the view and every section once more.
            void Reload()
            {
                view = Copy(view, view.User);
                window.SetView(view);
                foreach (var (id, data) in Data())
                {
                    window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, id, data));
                }
            }

            async Task Check(string when)
            {
                await pair.RunTicksSync(5);
                await pair.Client.WaitAssertion(() =>
                {
                    Assert.That(window.Page.Width, Is.GreaterThan(0), "Precondition: the frames lay the window out.");
                    CheckWhole(window.PageContent, when);
                    // The check measured everything for itself.
                    foreach (var control in Inside(window).Prepend(window))
                    {
                        control.InvalidateMeasure();
                    }
                });
                await pair.RunTicksSync(5);
            }
        });
    }

    /// <summary>
    /// No text that fits is cut, whatever the UI scale makes of its width, and buttons, counts and states never are.
    /// </summary>
    [Test]
    public async Task OnlyWhatDoesNotFitIsCut([Values(0.75f, 1f, 1.25f, 1.5f, 2f)] float scale)
    {
        await WithPanel(scale, (window, view) =>
        {
            var cut = 0;
            foreach (var skin in WolfgateSkins.All)
            {
                Skin(skin.Id);
                Pin(3);
                foreach (var size in Sizes)
                {
                    foreach (var tab in window.TabIds.ToList())
                    {
                        window.OpenTab(tab);
                        Layout(window, size);
                        var labels = Inside(window).OfType<WGPanelLabel>()
                            .Where(label => label.VisibleInTree && !string.IsNullOrEmpty(label.Text))
                            .Select(label => (Label: label, label.Width, label.IsCut))
                            .ToList();
                        cut += labels.Count(label => label.IsCut);
                        // Measured after all are read, since measuring changes what a label asks for.
                        var wrong = labels.Where(label => label.IsCut && NaturalWidth(label.Label) <= label.Width + 0.01f)
                            .Select(label => label.Label.Text)
                            .ToList();
                        Assert.That(wrong, Is.Empty, $"{skin.Id} {size} {tab}: cut although they fit");
                    }

                    var whole = Inside(window).OfType<WGPanelChip>().Cast<Control>()
                        .Concat(Inside(window.PageContent).OfType<Button>().Where(button => button.Parent is not WGToolRow))
                        .SelectMany(Inside)
                        .OfType<WGPanelLabel>()
                        .Where(label => label.IsCut)
                        .Select(label => label.Text)
                        .ToList();
                    Assert.That(whole, Is.Empty, $"{skin.Id} {size}: a button or a state is cut");
                }
            }

            Assert.That(cut, Is.GreaterThan(0), "The long names are cut.");
        });
    }

    /// <summary>The narrow list keeps its five filters on one line, and its search hint is whole at every width.</summary>
    [Test]
    public async Task TheNarrowListKeepsItsFiltersOnOneLine([Values(0.75f, 1f, 1.5f)] float scale)
    {
        await WithPanel(scale, (window, view) =>
        {
            foreach (var width in new[] { 820, 1000, 1200 })
            {
                Layout(window, new Vector2(width, 600));
                var filters = Inside(window.Players).OfType<Button>().ToList();
                Assert.That(filters.Select(button => MathF.Round(button.GlobalPosition.Y)).Distinct().Count(), Is.EqualTo(1), $"at {width}");
                var search = Inside(window.Players).OfType<WGPanelSearch>().Single();
                var hint = WGPlayerPanelParts.Label(search.PlaceHolder!, WGPanelStyle.Text);
                window.PageContent.AddChild(hint);
                Assert.That(NaturalWidth(hint), Is.LessThanOrEqualTo(search.Width - 10), $"The hint at {width}");
                window.PageContent.RemoveChild(hint);
            }
        });
    }

    private static WGPlayerPanelView Copy(WGPlayerPanelView view, NetUserId user) => new()
    {
        User = user,
        Username = view.Username,
        Character = view.Character,
        Body = view.Body,
        Connected = view.Connected,
        ViewerFlags = view.ViewerFlags,
        Sections = view.Sections,
    };

    /// <summary>A click on another player dims the page before the server has answered, and a refusal brings it back.</summary>
    [Test]
    public async Task APickDimsAtOnce()
    {
        await WithPanel(1, (window, view) =>
        {
            Layout(window, Sizes[2]);
            var overview = Inside(window).OfType<WGOverviewControl>().Single();
            Assert.That(overview.Modulate.A, Is.EqualTo(1f));
            window.Players.Search("Player 070");
            window.Players.PickLit();
            Assert.That(overview.Modulate.A, Is.LessThan(0.5f), "Nothing came from the server yet.");
            Assert.That(window.Quick.GetChild(0).Modulate.A, Is.LessThan(0.5f), "The Quick Actions dim with the page.");
            Assert.That(window.Players.Selected, Is.EqualTo(window.Players.Shown.First()), "The new player is highlighted.");
            window.SetResult(false, "Nobody by that account has been seen.");
            Assert.That(overview.Modulate.A, Is.EqualTo(1f));
            Assert.That(window.Quick.GetChild(0).Modulate.A, Is.EqualTo(1f));
            Assert.That(window.Players.Selected, Is.EqualTo(view.User), "The one before is highlighted again.");
        });
    }

    /// <summary>A tool's tooltip stands under it and a quick action's beside the column, and neither leaves the screen.</summary>
    [Test]
    public void ToolTipsKeepOffTheQuickActions()
    {
        var screen = new Vector2(1280, 720);
        var size = new Vector2(300, 90);
        var tool = UIBox2.FromDimensions(new Vector2(720, 270), new Vector2(280, 28));
        var under = WGPanelToolTip.PlaceFor(tool, size, screen, false);
        Assert.That(under.X + size.X, Is.LessThanOrEqualTo(tool.Right));
        Assert.That(under.Y, Is.GreaterThanOrEqualTo(tool.Bottom));
        var low = UIBox2.FromDimensions(new Vector2(720, 680), new Vector2(280, 28));
        Assert.That(WGPanelToolTip.PlaceFor(low, size, screen, false).Y + size.Y, Is.LessThanOrEqualTo(low.Top));
        var quick = UIBox2.FromDimensions(new Vector2(1026, 500), new Vector2(168, 28));
        Assert.That(WGPanelToolTip.PlaceFor(quick, size, screen, true).X + size.X, Is.LessThanOrEqualTo(quick.Left));
    }

    [Test]
    public async Task TheKeyboardFindsAPlayer()
    {
        await WithPanel(1, (window, view) =>
        {
            NetUserId? picked = null;
            window.Players.OnPicked += user => picked = user;
            window.Players.Search("Player 07");
            var shown = window.Players.Shown.ToList();
            Assert.That(shown, Has.Count.EqualTo(10));
            window.Players.PickLit();
            Assert.That(picked, Is.EqualTo(shown[0]), "Enter opens the first match.");
            window.Players.MoveLit(1);
            window.Players.MoveLit(1);
            Assert.That(window.Players.Lit, Is.EqualTo(shown[1]));
            window.Players.PickLit();
            Assert.That(picked, Is.EqualTo(shown[1]));
            window.Players.Search("Player 08");
            Assert.That(window.Players.Lit, Is.Null, "Typing drops the highlight.");
            window.Players.Search("nobody has this name");
            window.Players.PickLit();
            Assert.That(picked, Is.EqualTo(shown[1]), "Enter on an empty list does nothing.");
        });
    }

    /// <summary>Opens a window full of made-up data at a UI scale, runs the checks on the client and puts everything back.</summary>
    private static Task WithPanel(float scale, Action<WGPlayerPanelWindow, WGPlayerPanelView> check)
    {
        return WithPanel(scale, (pair, window, view) => pair.Client.WaitAssertion(() => check(window, view)));
    }

    private static async Task WithPanel(float scale, Func<TestPair, WGPlayerPanelWindow, WGPlayerPanelView, Task> check)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var map = await pair.CreateTestMap();
        WGPlayerPanelView view = null!;
        WGPlayerPanelData? tools = null;
        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(session, includeDeAdmin: true))
                admins.ReAdmin(session);
            else
                admins.PromoteHost(session);

            server.PlayerMan.SetAttachedEntity(session, server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords));
            view = panels.BuildView(panels.Request(session, session.UserId)!);
            // The real verbs, with their real names and groups.
            tools = panels.Section(WGPlayerPanelIds.Tools)!.GetData(panels.Request(session, session.UserId)!, null);
        });
        view.Character = LongName;
        view.Username = "a_username_of_thirty_two_letters";

        var skin = client.CfgMan.GetCVar(WolfgateCVars.UiStyle);
        var favorites = client.CfgMan.GetCVar(WGPlayerPanelCVars.Favorites);
        var oldScale = client.CfgMan.GetCVar(CVars.DisplayUIScale);
        var auto = client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
        await client.WaitPost(() =>
        {
            client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
            client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
            _client = client;
        });
        await pair.RunTicksSync(5);
        WGPlayerPanelWindow window = null!;
        try
        {
            await client.WaitAssertion(() =>
            {
                window = new WGPlayerPanelWindow();
                window.OpenCentered();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.01f), "Precondition: the scale is set.");
                window.Players.Update(new WGPlayerPanelRosterMessage(true, Roster(view.User), new List<NetUserId>()));
                window.SetView(view);
                foreach (var (id, data) in Data().Append((WGPlayerPanelIds.Tools, tools)))
                {
                    window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, id, data));
                }

                window.SetResult(true, new string('r', 300));
            });
            await check(pair, window, view);
        }
        finally
        {
            await client.WaitPost(() =>
            {
                window?.Close();
                client.CfgMan.SetCVar(WolfgateCVars.UiStyle, skin);
                client.CfgMan.SetCVar(WGPlayerPanelCVars.Favorites, favorites);
                client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, auto);
            });
        }

        await pair.CleanReturnAsync();
    }

    [ThreadStatic]
    private static Robust.UnitTesting.RobustIntegrationTest.ClientIntegrationInstance? _client;

    private static void Skin(string id)
    {
        _client!.CfgMan.SetCVar(WolfgateCVars.UiStyle, id);
    }

    /// <summary>Pins this many tools. The first asks before it runs, the second has a very long name.</summary>
    private static void Pin(int count)
    {
        var entries = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var name = i == 1 ? new string('M', 60) : $"Tool {i}";
            entries.Add($"{(i == 0 ? "!" : string.Empty)}Tests/{i}|{name}");
        }

        _client!.CfgMan.SetCVar(WGPlayerPanelCVars.Favorites, string.Join(";", entries));
        // The panel hears of a change from the system, which a toggle there and back makes speak.
        var memory = _client.System<WGPlayerPanelClientSystem>();
        var tool = new WGPlayerPanelTool { Key = "Tests/Toggle", Name = "Toggle" };
        memory.ToggleFavorite(tool);
        memory.ToggleFavorite(tool);
    }

    private static void Layout(Control window, Vector2 size)
    {
        window.SetSize = size;
        // The first pass tells the window its width, the second lays out what that changed.
        for (var i = 0; i < 2; i++)
        {
            foreach (var control in Inside(window).Prepend(window))
            {
                control.InvalidateMeasure();
            }

            window.Measure(size);
            window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
        }
    }

    private static void CheckPage(WGPlayerPanelWindow window, string when)
    {
        var left = window.Page.GlobalPosition.X;
        var right = left + window.Page.Width + 1;
        foreach (var control in Inside(window.PageContent).Where(control => control.VisibleInTree))
        {
            // A cut text keeps the size it was given.
            Assert.That(control.GlobalPosition.X, Is.GreaterThanOrEqualTo(left - 1), $"{when}: {control.GetType().Name} starts outside the page.");
            Assert.That(control.GlobalPosition.X + control.Width, Is.LessThanOrEqualTo(right), $"{when}: {control.GetType().Name} is wider than the page.");
        }

        foreach (var button in Inside(window.PageContent).OfType<Button>().Where(button => button.VisibleInTree))
        {
            Assert.That(button.Height, Is.EqualTo(28).Within(0.5f), $"{when}: {WGPlayerPanelParts.TextOf(button)}");
        }

        CheckWhole(window.PageContent, when);
        foreach (var row in Inside(window.PageContent).OfType<WGPanelHeadingRow>().Where(row => row.VisibleInTree))
        {
            Assert.That(row.Actions.GlobalPosition.X + row.Actions.Width, Is.LessThanOrEqualTo(row.GlobalPosition.X + row.Width + 1), $"{when}: a heading's buttons");
        }

        foreach (var box in Inside(window.PageContent).OfType<PanelContainer>().Where(box => box.VisibleInTree && box.HasStyleClass(WGPanelStyle.Notice)))
        {
            var button = Inside(box).OfType<Button>().Single();
            Assert.That(button.GlobalPosition.X, Is.GreaterThanOrEqualTo(box.GlobalPosition.X), when);
            Assert.That(button.GlobalPosition.Y, Is.GreaterThanOrEqualTo(box.GlobalPosition.Y), when);
            Assert.That(button.GlobalPosition.X + button.Width, Is.LessThanOrEqualTo(box.GlobalPosition.X + box.Width), $"{when}: a problem's button is inside its box");
            Assert.That(button.GlobalPosition.Y + button.Height, Is.LessThanOrEqualTo(box.GlobalPosition.Y + box.Height), $"{when}: a problem's button is inside its box");
        }

        foreach (var lines in Inside(window.PageContent).OfType<WGPanelLines>().Where(lines => lines.VisibleInTree))
        {
            Assert.That(lines.Children.OfType<WGPanelLine>().Select(line => MathF.Round(line.Slot.Width)).Distinct().Count(), Is.LessThanOrEqualTo(1), $"{when}: the names of a block");
            foreach (var line in lines.Children.OfType<WGPanelLine>())
            {
                // The first line of a text that wraps is as high as a line of the panel; other values are one line.
                var value = line.GetChild(line.ChildCount - 1) is RichTextLabel text ? text : line.GetChild(1);
                var middle = value is RichTextLabel ? value.GlobalPosition.Y + 11 : value.GlobalPosition.Y + value.Height / 2;
                Assert.That(line.Key.GlobalPosition.Y + line.Key.Height / 2, Is.EqualTo(middle).Within(1.5f), $"{when}: {line.Key.Text} and its value");
            }
        }
    }

    /// <summary>
    /// Compares what every control needs with what it got: each stands inside its parent, those under each other or in a
    /// grid don't overlap, no line of text is cut in its height, and only a text made to be cut is cut in its width.
    /// </summary>
    private static void CheckWhole(Control region, string when)
    {
        var faults = new List<string>();
        var controls = Inside(region).Where(control => control.VisibleInTree && control.Parent is not WGPanelIcon).ToList();
        foreach (var control in controls)
        {
            var parent = control.Parent!;
            var box = Box(control);
            var around = Box(parent);
            // What scrolls is as long as it is, and a scroll bar's owner places it itself.
            if (parent is not ScrollContainer
                && (box.Left < around.Left - 1.5f || box.Top < around.Top - 1.5f || box.Right > around.Right + 1.5f || box.Bottom > around.Bottom + 1.5f))
                faults.Add($"{Describe(control)} reaches out of {Describe(parent)}: {box} in {around}");

            if (control is WGPanelGrid or BoxContainer)
            {
                var children = control.Children.Where(child => child.Visible && child.Height > 0 && child.Width > 0).ToList();
                for (var i = 0; i < children.Count; i++)
                {
                    // In a row of the grid the next few matter, in a box the next one.
                    for (var j = i + 1; j < Math.Min(children.Count, i + 4); j++)
                    {
                        var one = Box(children[i]);
                        var two = Box(children[j]);
                        if (one.Left < two.Right - 1.5f && two.Left < one.Right - 1.5f && one.Top < two.Bottom - 1.5f && two.Top < one.Bottom - 1.5f)
                            faults.Add($"{Describe(children[i])} and {Describe(children[j])} overlap");
                    }
                }
            }
        }

        // Measured last, since this replaces what the layout asked for.
        foreach (var control in controls)
        {
            var width = control.Width;
            var height = control.Height;
            switch (control)
            {
                case Label { Text.Length: > 0 } label:
                    label.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                    if (label.DesiredSize.Y - label.Margin.SumVertical > height + 1.5f)
                        faults.Add($"{Describe(label)} needs a height of {label.DesiredSize.Y} and has {height}");

                    if (!label.ClipText && !label.RectClipContent && !label.Parent!.RectClipContent && label.DesiredSize.X - label.Margin.SumHorizontal > width + 1.5f)
                        faults.Add($"{Describe(label)} needs a width of {label.DesiredSize.X} and has {width}");

                    break;
                case RichTextLabel text:
                    text.Measure(new Vector2(width + text.Margin.SumHorizontal, float.PositiveInfinity));
                    if (text.DesiredSize.Y - text.Margin.SumVertical > height + 1.5f)
                        faults.Add($"{Describe(text)} needs a height of {text.DesiredSize.Y} and has {height}");

                    break;
                case Button button:
                    button.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                    if (button.DesiredSize.X - button.Margin.SumHorizontal > width + 1.5f)
                        faults.Add($"{Describe(button)} needs a width of {button.DesiredSize.X} and has {width}");

                    break;
            }
        }

        Assert.That(faults, Is.Empty, when);
    }

    private static UIBox2 Box(Control control)
    {
        return UIBox2.FromDimensions(control.GlobalPosition, control.Size);
    }

    private static string Describe(Control control)
    {
        var text = control switch
        {
            Label label => label.Text,
            RichTextLabel rich => rich.GetMessage(),
            WGToolRow tool => tool.Tool.Name,
            _ => WGPlayerPanelParts.TextOf(control),
        };
        return $"{control.GetType().Name} \"{text}\"";
    }

    private static Dictionary<int, UIBox2> Places(WGHeaderControl header)
    {
        return header.Actions.Where(button => button.Visible)
            .Select((button, index) => (index, UIBox2.FromDimensions(button.GlobalPosition, button.Size)))
            .ToDictionary(entry => entry.index, entry => entry.Item2);
    }

    private static float NaturalWidth(Label label)
    {
        var clip = label.ClipText;
        var rect = label.RectClipContent;
        label.ClipText = false;
        label.InvalidateMeasure();
        label.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var width = label.DesiredSize.X;
        label.ClipText = clip;
        label.RectClipContent = rect;
        return width;
    }

    private static IEnumerable<Control> Inside(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Inside(child))
            {
                yield return deeper;
            }
        }
    }

    #region Made-up data

    private static List<WGPlayerPanelRow> Roster(NetUserId open)
    {
        var rows = new List<WGPlayerPanelRow>();
        for (var i = 0; i < 150; i++)
        {
            rows.Add(new WGPlayerPanelRow(i == 0 ? open : new NetUserId(Guid.NewGuid()), $"username_{i}", i == 1 ? new string('W', 60) : $"Player {i:000}",
                "TSFMC Marine With a Long Title", "Kestrel", "TSFMC", i % 2 == 0 ? Color.Blue : null,
                (WGPlayerPanelState) (i % 6), (WGPlayerPanelRowFlags) (i % 32)));
        }

        return rows;
    }

    private static WGPlayerPanelHeaderData HeaderData(bool frozen) => new()
    {
        Job = "TSFMC Marine",
        Company = "TSFMC",
        Place = "Kestrel's Rest",
        State = WGPlayerPanelState.Hurt,
        Frozen = frozen,
        Ping = 76,
        ConnectedMinutes = 123,
        IdleMinutes = 45,
    };

    private static List<WGPlayerPanelTimelineEntry> Timeline()
    {
        return Enumerable.Range(0, 23)
            .Select(i => new WGPlayerPanelTimelineEntry(TimeSpan.FromMinutes(i), (WGPlayerPanelMoment) (i % 7), $"Entry {i}"))
            .ToList();
    }

    private static IEnumerable<(string Id, WGPlayerPanelData? Data)> Data()
    {
        yield return (WGPlayerPanelIds.Header, HeaderData(false));

        var overview = new WGPlayerPanelOverviewData();
        overview.Problems.Add(new WGPlayerPanelProblem("comment", "Open ticket #14", Ticket: true));
        overview.Problems.Add(new WGPlayerPanelProblem("note-sticky", "Handover note from Staff: Asked about her faction lock, solved.", WGPlayerPanelIds.Record));
        overview.Problems.Add(new WGPlayerPanelProblem("note-sticky", string.Join(" ", Enumerable.Repeat("handover", 30)), WGPlayerPanelIds.Record));
        overview.Account.Add(new WGPlayerPanelLine("wg-player-panel-line-playtime", "312 h"));
        overview.Account.Add(new WGPlayerPanelLine("wg-player-panel-line-notes", "2"));
        overview.Account.Add(new WGPlayerPanelLine("wg-player-panel-line-shared", "1"));
        overview.Character.Add(new WGPlayerPanelLine("wg-player-panel-line-species", "Human"));
        overview.Character.Add(new WGPlayerPanelLine("wg-player-panel-line-job", "TSFMC Marine With a Long Title"));
        yield return (WGPlayerPanelIds.Overview, overview);

        yield return (WGPlayerPanelIds.Round, new WGPlayerPanelRoundData(Timeline()));
        yield return (WGPlayerPanelIds.Round, new WGPlayerPanelLogsData(Enumerable.Range(0, 3)
            .Select(i => new WGPlayerPanelLogEntry(DateTime.UtcNow, string.Join(" ", Enumerable.Repeat("entry", 60))))
            .ToList()));

        yield return (WGPlayerPanelIds.Record, new WGPlayerPanelRecordData
        {
            Handover = "Asked about her faction lock, solved.",
            HandoverBy = "Ines",
            Notes = new List<WGPlayerPanelRecordEntry> { new(DateTime.UtcNow, "Warned for blocking the dock", "Ines", true) },
            NotesTotal = 12,
            Bans = new List<WGPlayerPanelRecordEntry> { new(DateTime.UtcNow, "Ran amok", "Ines", false) },
            BansTotal = 1,
            Whitelisted = false,
            JobWhitelists = 3,
            Playtime = Enumerable.Range(0, 6).Select(i => new WGPlayerPanelPlaytime($"A job with a long name {i}", TimeSpan.FromHours(100 * i))).ToList(),
        });
        yield return ("BankLedger", null);
        yield return ("Assist", null);
    }

    #endregion
}
