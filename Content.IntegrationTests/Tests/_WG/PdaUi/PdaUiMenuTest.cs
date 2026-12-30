#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.PdaUi;
using Content.Client._WG.Xenobiology.Bounties;
using Content.Client.Cargo.UI;
using Content.Client.CartridgeLoader.Cartridges;
using Content.Shared._WG.PdaUi;
using Content.Shared._WG.Xenobiology.Bounties;
using Content.Shared.Cargo;
using Content.Shared.CartridgeLoader;
using Content.Shared.MassMedia.Systems;
using Content.Shared.PDA;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.PdaUi;

/// <summary>
/// The PDA shell lists programs with their install state, shows the details and settings the
/// server sends, marks the running program, switches views without losing the program host and grows for a program
/// that asks.
/// </summary>
[TestFixture]
[TestOf(typeof(PdaOsMenu))]
public sealed class PdaUiMenuTest
{
    [Test]
    public async Task MainViewShowsProgramsAndStateTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
        });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var noteUid = new EntityUid(1);
            var newsUid = new EntityUid(2);
            var noteNet = new NetEntity(1);
            var newsNet = new NetEntity(2);
            var programs = new List<(EntityUid, CartridgeComponent)>
            {
                (noteUid, new CartridgeComponent { ProgramName = "notekeeper-program-name" }),
                (newsUid, new CartridgeComponent
                {
                    ProgramName = "news-read-program-name",
                    InstallationStatus = InstallationStatus.Installed,
                }),
            };

            var menu = new PdaOsMenu();
            menu.UpdateAvailablePrograms(programs);

            // Navigation labels must take layout space, not just be present as text.
            menu.HomeButton.Measure(new Vector2(200, 100));
            Assert.That(menu.HomeButton.DesiredSize.X, Is.GreaterThan(30),
                "the navigation label is laid out next to its icon");

            var list = ProgramList(menu);
            Assert.That(list.ChildCount, Is.EqualTo(2), "one row per program");

            var first = (PdaProgramRow) list.GetChild(0);
            Assert.That(first.ProgramUid, Is.EqualTo(noteUid));
            Assert.That(first.ProgramName, Is.EqualTo(Loc.GetString("notekeeper-program-name")));
            Assert.That(first.Action.Visible, Is.True, "a cartridge offers installation");
            Assert.That(first.Action.Text, Is.EqualTo(Loc.GetString("cartridge-bound-user-interface-install-button")));

            var second = (PdaProgramRow) list.GetChild(1);
            Assert.That(second.Action.Text, Is.EqualTo(Loc.GetString("cartridge-bound-user-interface-uninstall-button")));

            var pdaState = new PdaUpdateState(
                new List<NetEntity> { noteNet, newsNet },
                activeUI: null,
                flashlightEnabled: false,
                hasPen: false,
                hasPai: false,
                pdaOwnerInfo: new PdaIdInfoText
                {
                    ActualOwnerName = "Tester",
                    IdOwner = "Tester",
                    JobTitle = "Engineer",
                    StationAlertLevel = "green",
                    StationAlertColor = Color.Green,
                    WarLevel = "COLD",
                    CurrentDate = new DateTime(2026, 11, 21),
                },
                balance: 0,
                ownedShipName: null,
                stationName: "Test Station",
                address: "1234",
                notificationsEnabled: false,
                hasDisk: false);

            menu.UpdateState(pdaState);

            Assert.That(first.Status, Is.Null, "no program is marked before one is hosted");
            menu.SetActiveProgram(noteUid);

            Assert.That(first.Status, Is.EqualTo(Loc.GetString("pda-ui-status-running")),
                "the hosted program is marked as running");
            Assert.That(second.Status, Is.Null, "an idle program is not marked");
            Assert.That(menu.NotificationsButton.State, Is.EqualTo(Loc.GetString("pda-ui-toggle-off")));

            // The eject button follows the transmitted disk occupancy.
            Assert.That(menu.EjectDiskButton.IsActive, Is.False, "no disk inserted");
            pdaState.HasDisk = true;
            menu.UpdateState(pdaState);
            Assert.That(menu.EjectDiskButton.IsActive, Is.True, "disk inserted enables ejection");

            menu.ToProgramView("Notes");
            Assert.That(menu.ProgramView.Visible, Is.True);

            menu.ToSettings();
            Assert.That(menu.SettingsButton.IsCurrent, Is.True);
            Assert.That(menu.ProgramView.Visible, Is.False);

            menu.ToInfo();
            Assert.That(menu.InfoButton.IsCurrent, Is.True);
            Assert.That(menu.SettingsButton.IsCurrent, Is.False);
            Assert.That(menu.ProgramView.Visible, Is.False);

            menu.ToHomeScreen();
            Assert.That(menu.HomeButton.IsCurrent, Is.True);
            Assert.That(menu.ProgramView.Visible, Is.False);

            // A program title with an icon opens without touching the previous icon state.
            var icon = PdaProgramIcons.Get("notekeeper-program-name");
            Assert.That(icon, Is.Not.Null);
            menu.ToProgramView("Notekeeper", icon);

            // Stock cartridge controls pick up the PDA button and input classes.
            var fragment = new BoxContainer();
            var button = new Button { Text = "Ok" };
            var input = new LineEdit();
            fragment.AddChild(button);
            fragment.AddChild(input);
            PdaAppTheme.Apply(fragment);
            Assert.That(button.HasStyleClass(PdaAppTheme.ButtonClass), Is.True);
            Assert.That(input.HasStyleClass(PdaAppTheme.InputClass), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Report 3120: a ship with a square bracket in its name threw while the PDA took its state, which made the client
    /// load the whole game again. Names players type show as typed.
    /// </summary>
    [Test]
    public async Task BracketsInNamesShowAsTypedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        const string ship = "A Star Named Kyphrus [Kmy.] PDV-264";
        const string person = "Jericho [Kmy.]";

        await client.WaitAssertion(() =>
        {
            var menu = new PdaOsMenu();
            menu.UpdateState(new PdaUpdateState(
                new List<NetEntity>(),
                activeUI: null,
                flashlightEnabled: false,
                hasPen: false,
                hasPai: false,
                pdaOwnerInfo: new PdaIdInfoText
                {
                    ActualOwnerName = "[Owner.]",
                    IdOwner = "[Holder.]",
                    JobTitle = "[Job.]",
                    CompanyName = "[Company.]",
                    CompanyColor = Color.White,
                    StationAlertLevel = "green",
                    StationAlertColor = Color.Green,
                    WarLevel = "COLD",
                },
                balance: 0,
                ownedShipName: ship,
                stationName: ship,
                address: "1234",
                notificationsEnabled: false,
                hasDisk: false));

            var rows = RichTexts(menu).ToList();
            Assert.That(rows.Count(row => row.Contains(ship)), Is.EqualTo(2), "the station and the registered ship");
            foreach (var name in new[] { "[Owner.]", "[Holder.]", "[Job.]", "[Company.]" })
            {
                Assert.That(rows.Any(row => row.Contains(name)), Is.True, name);
            }

            var news = new NewsReaderUiFragment();
            news.UpdateState(new NewsArticle { Title = "Title", Content = "Text", Author = person }, 1, 1, false);
            Assert.That(RichTexts(news).Any(row => row.Contains(person)), Is.True, "the article's author");

            var history = new XenobiologyBountyHistoryEntry(new XenobiologyBountyHistoryData
            {
                Id = "XB001",
                Bounty = "BountyExtractAnyThree",
                Result = XenobiologyBountyResult.Skipped,
                ActorName = person,
            });
            Assert.That(RichTexts(history).Any(row => row.Contains(person)), Is.True, "who skipped the bounty");

            var cargo = new BountyHistoryEntry(new CargoBountyHistoryData
            {
                Id = "NT001",
                Bounty = "CCBountyBun",
                Result = CargoBountyHistoryData.BountyResult.Skipped,
                ActorName = person,
            });
            Assert.That(RichTexts(cargo).Any(row => row.Contains(person)), Is.True, "who skipped the cargo bounty");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The words each rich text label under a control shows, without its tags.</summary>
    private static IEnumerable<string> RichTexts(Control control)
    {
        foreach (var child in control.Children)
        {
            if (child is RichTextLabel label)
                yield return string.Concat(label.Nodes.Where(node => node.Name == null).Select(node => node.Value.StringValue));

            foreach (var text in RichTexts(child))
            {
                yield return text;
            }
        }
    }

    [Test]
    public async Task NotificationToggleFlipsLoaderSettingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var sEntMan = server.ResolveDependency<IEntityManager>();

        EntityUid pda = default;
        await server.WaitPost(() =>
        {
            pda = sEntMan.Spawn("PassengerPDA", MapCoordinates.Nullspace);
        });

        await server.WaitAssertion(() =>
        {
            var loader = sEntMan.GetComponent<CartridgeLoaderComponent>(pda);
            Assert.That(loader.NotificationsEnabled, Is.True, "program notifications default on");

            sEntMan.EventBus.RaiseLocalEvent(pda,
                new PdaToggleNotificationsMessage { UiKey = PdaUiKey.Key });
            Assert.That(loader.NotificationsEnabled, Is.False);

            sEntMan.EventBus.RaiseLocalEvent(pda,
                new PdaToggleNotificationsMessage { UiKey = PdaUiKey.Key });
            Assert.That(loader.NotificationsEnabled, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProgramIconsLoadTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var cache = pair.Client.ResolveDependency<IResourceCache>();

        await pair.Client.WaitAssertion(() =>
        {
            var icons = (Dictionary<string, SpriteSpecifier>) typeof(PdaProgramIcons)
                .GetField("Icons", BindingFlags.NonPublic | BindingFlags.Static)!
                .GetValue(null)!;

            Assert.That(icons, Is.Not.Empty);

            // Program icons are Font Awesome textures; an RSI state still works for one that isn't.
            var cached = new Dictionary<ResPath, RSI>();
            foreach (var (program, specifier) in icons)
            {
                switch (specifier)
                {
                    case SpriteSpecifier.Rsi rsi:
                        if (!cached.TryGetValue(rsi.RsiPath, out var sheet))
                        {
                            sheet = cache.GetResource<RSIResource>(rsi.RsiPath).RSI;
                            cached[rsi.RsiPath] = sheet;
                        }

                        Assert.That(sheet.TryGetState(rsi.RsiState, out _), Is.True,
                            $"{program} points at missing state {rsi.RsiState}");
                        break;
                    case SpriteSpecifier.Texture texture:
                        Assert.That(cache.TryGetResource<TextureResource>(texture.TexturePath, out _), Is.True,
                            $"{program} points at a missing texture {texture.TexturePath}");
                        break;
                    default:
                        Assert.Fail($"{program} has an icon of an unexpected kind: {specifier.GetType().Name}");
                        break;
                }
            }

            // Window chrome glyphs and the title mark must load too.
            foreach (var field in typeof(PdaIcons).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.GetValue(null) is not SpriteSpecifier specifier)
                    continue;

                switch (specifier)
                {
                    case SpriteSpecifier.Rsi rsi:
                        Assert.That(cache.GetResource<RSIResource>(rsi.RsiPath).RSI
                                .TryGetState(rsi.RsiState, out _),
                            Is.True, $"{field.Name} points at missing state {rsi.RsiState}");
                        break;
                    case SpriteSpecifier.Texture texture:
                        Assert.That(cache.TryGetResource<TextureResource>(texture.TexturePath, out _),
                            Is.True, $"{field.Name} points at a missing texture");
                        break;
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A program that asks for a bigger window grows the PDA while its view shows; any other view gives the size back.</summary>
    [Test]
    public async Task ProgramSizeGrowsAndRestoresTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        PdaOsMenu laidOut = default!;
        PdaOsMenu fresh = default!;
        Vector2 start = default;

        await client.WaitPost(() =>
        {
            laidOut = new PdaOsMenu();
            laidOut.OpenCenteredLeft();
            start = laidOut.SetSize;
        });
        await client.WaitRunTicks(3);

        await client.WaitAssertion(() =>
        {
            var screen = ui.RootControl.Size;
            Assert.That(screen.X, Is.GreaterThan(SizedProgram.Wanted.X + 24f), "the test screen fits the whole request");

            laidOut.ProgramView.AddChild(new SizedProgram());
            laidOut.ToProgramView("Contracts");
            Assert.That(laidOut.SetSize, Is.EqualTo(SizedProgram.Wanted), "the window grows to what the program asks");
            OnScreen(laidOut, screen);

            laidOut.ToInfo();
            Assert.That(laidOut.SetSize, Is.EqualTo(start), "another view gives the old size back");
            laidOut.ToProgramView("Contracts");
            laidOut.ToHomeScreen();
            Assert.That(laidOut.SetSize, Is.EqualTo(start), "home gives the old size back");
            laidOut.Close();

            // Reopening on a running program: hosted in the frame the window opens, before any layout.
            fresh = new PdaOsMenu();
            fresh.OpenCenteredLeft();
            fresh.ProgramView.AddChild(new SizedProgram());
            fresh.ToProgramView("Contracts");
            Assert.That(fresh.SetSize, Is.EqualTo(SizedProgram.Wanted), "a window opened on the program grows too");
        });
        await client.WaitRunTicks(3);

        await client.WaitAssertion(() =>
        {
            Assert.That(fresh.Size, Is.EqualTo(SizedProgram.Wanted), "layout keeps the grown size");
            OnScreen(fresh, ui.RootControl.Size);
            fresh.Close();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2720: a PDA closed on a grown program and opened again stays where it was.</summary>
    [Test]
    public async Task ReopeningOnAProgramKeepsThePlaceTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var corner = new Vector2(200f, 40f);

        for (var i = 0; i < 2; i++)
        {
            PdaOsMenu menu = default!;
            await client.WaitPost(() =>
            {
                menu = new PdaOsMenu();
                menu.Open(corner);
            });
            await client.WaitRunTicks(3);

            await client.WaitAssertion(() =>
            {
                menu.ProgramView.AddChild(new SizedProgram());
                menu.ToProgramView("Contracts");
                Assert.That(menu.SetSize, Is.EqualTo(SizedProgram.Wanted));
                Assert.That(menu.Position, Is.EqualTo(corner), "the reopened window moved.");
                menu.Close();
            });
        }

        await pair.CleanReturnAsync();
    }

    private static void OnScreen(Control window, Vector2 screen)
    {
        Assert.That(window.Position.X, Is.GreaterThanOrEqualTo(0f));
        Assert.That(window.Position.Y, Is.GreaterThanOrEqualTo(0f));
        Assert.That(window.Position.X + window.SetSize.X, Is.LessThanOrEqualTo(screen.X + 0.5f));
        Assert.That(window.Position.Y + window.SetSize.Y, Is.LessThanOrEqualTo(screen.Y + 0.5f));
    }

    /// <summary>A hosted program that asks for the size the contracts app does.</summary>
    private sealed class SizedProgram : Control, IPdaProgramSize
    {
        public static readonly Vector2 Wanted = new(900f, 660f);

        public Vector2 WindowSize => Wanted;
    }

    private static BoxContainer ProgramList(PdaOsMenu menu)
    {
        return (BoxContainer) typeof(PdaOsMenu)
            .GetProperty("ProgramList", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(menu)!;
    }
}
