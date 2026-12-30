#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.PlayerPanel;
using Content.Server._WG.PlayerPanel;
using Content.Server.Administration.Managers;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._WG.PlayerPanel;

/// <summary>
/// Every section of the Player Panel has a name, an icon, a flag, a client half and a tab to stand in, and one that a
/// module adds shows up, runs and refuses without a change to the panel.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPlayerPanelSection))]
public sealed class PlayerPanelSectionsTest
{
    [Test]
    public async Task EverySectionIsWhole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var sections = new List<WGPlayerPanelSection>();
        var controls = new List<string>();

        await client.WaitPost(() =>
        {
            var factory = client.ResolveDependency<IDynamicTypeFactory>();
            foreach (var type in WGPlayerPanelWindow.FindControls(client.ResolveDependency<IReflectionManager>()))
            {
                controls.Add(((WGPlayerPanelSectionControl) factory.CreateInstance(type)).Id);
            }
        });

        await server.WaitAssertion(() =>
        {
            sections = server.System<WGPlayerPanelSystem>().Sections.ToList();
            var loc = server.ResolveDependency<ILocalizationManager>();
            var tabs = sections.Where(section => section.Tab == section.Id).Select(section => section.Id).Append(WGPlayerPanelIds.Header).ToHashSet();
            Assert.That(sections, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var section in sections)
                {
                    var what = section.GetType().Name;
                    Assert.That(section.Id, Is.Not.Empty, $"{what} has no id.");
                    Assert.That(loc.HasString(section.Name), Is.True, $"{what} has no name.");
                    Assert.That(section.Flags, Is.Not.EqualTo(AdminFlags.None), $"{what} has no flag.");
                    Assert.That(section.Works, Is.Not.EqualTo(WGPlayerPanelWorks.None), $"{what} works on nothing.");
                    Assert.That(tabs, Does.Contain(section.Tab), $"{what} stands in the tab {section.Tab}, which there isn't.");
                    Assert.That(controls, Does.Contain(section.Id), $"{what} has no WGPlayerPanelSectionControl on the client.");
                    Assert.That(section.Actions.Select(action => action.Id), Is.Unique, $"{what} has two actions with one id.");

                    foreach (var action in section.Actions)
                    {
                        Assert.That(loc.HasString(action.Name), Is.True, $"{what}/{action.Id} has no name.");
                        Assert.That(action.Flags, Is.Not.EqualTo(AdminFlags.None), $"{what}/{action.Id} has no flag.");
                        if (action.Warning is { } warning)
                            Assert.That(loc.HasString(warning), Is.True, $"{what}/{action.Id} has no text for its warning.");
                    }
                }

                Assert.That(controls, Is.Unique, "Two client halves have one id.");
                foreach (var control in controls)
                {
                    Assert.That(sections.Any(section => section.Id == control), Is.True, $"The client half {control} has no section on the server.");
                }
            });
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var section in sections)
                {
                    Assert.That(WGFontAwesome.TryGetGlyph(section.Icon, out _), Is.True, $"{section.Id}'s icon {section.Icon} isn't in Font Awesome.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A module's section needs its two classes and nothing in the panel.</summary>
    [Test]
    public async Task AnAddedSectionShowsUpAndRuns()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var section = new TestSection();
        var wasAdmin = false;
        WGPlayerPanelView view = null!;

        await server.WaitAssertion(() =>
        {
            wasAdmin = admins.IsAdmin(session);
            if (!wasAdmin)
                admins.PromoteHost(session);

            panels.Register(section);
            view = panels.BuildView(panels.Request(session, session.UserId)!);
            var info = view.Sections.Single(listed => listed.Id == section.Id);
            Assert.Multiple(() =>
            {
                Assert.That(info.Actions.Select(action => action.Id), Is.EqualTo(new[] { TestSection.Safe, TestSection.Hard }));
                Assert.That(info.Actions[1].Warning, Is.Not.Null);
                Assert.That(info.Blocked, Is.Null);
            });

            section.Hidden = true;
            Assert.That(panels.BuildView(panels.Request(session, session.UserId)!).Sections.Any(listed => listed.Id == section.Id), Is.False,
                "A section that doesn't apply to the player isn't listed.");
            section.Hidden = false;

            var done = panels.Run(session, session.UserId, null, section.Id, TestSection.Safe, new WGPlayerPanelTextArgs("text")).GetAwaiter().GetResult();
            var asked = panels.Run(session, session.UserId, null, section.Id, TestSection.Hard).GetAwaiter().GetResult();
            var hard = panels.Run(session, session.UserId, null, section.Id, TestSection.Hard, confirmed: true).GetAwaiter().GetResult();
            var unknown = panels.Run(session, session.UserId, null, section.Id, "Nothing").GetAwaiter().GetResult();
            Assert.Multiple(() =>
            {
                Assert.That(done.Done, Is.True);
                Assert.That(done.Text, Is.EqualTo("text"));
                Assert.That(asked.Done, Is.False, "A warning has to be confirmed.");
                Assert.That(hard.Done, Is.True);
                Assert.That(unknown.Done, Is.False);
                Assert.That(section.Ran, Is.EqualTo(new[] { TestSection.Safe, TestSection.Hard }));
            });
        });

        await pair.Client.WaitAssertion(() =>
        {
            var window = new WGPlayerPanelWindow();
            var control = new TestControl();
            window.Register(control);
            window.OpenCentered();
            window.SetView(view);
            Assert.That(window.TabIds, Does.Contain(TestSection.SectionId));

            window.OpenTab(TestSection.SectionId);
            window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, TestSection.SectionId, new WGPlayerPanelHeaderData()));
            Assert.Multiple(() =>
            {
                Assert.That(window.Tab, Is.EqualTo(TestSection.SectionId));
                Assert.That(control.Visible, Is.True);
                Assert.That(control.Shown, Is.EqualTo(1));
                Assert.That(control.Button!.Disabled, Is.False);
            });

            // Data for a player who isn't open any more is dropped.
            window.SetSection(new WGPlayerPanelSectionMessage(new NetUserId(Guid.NewGuid()), null, TestSection.SectionId, new WGPlayerPanelHeaderData()));
            Assert.That(control.Shown, Is.EqualTo(1));

            view.ViewerFlags = AdminFlags.Admin;
            window.SetView(view);
            Assert.That(control.Button!.Disabled, Is.True, "The button greys itself without the flag.");
            window.Close();
        });

        await server.WaitPost(() =>
        {
            panels.Unregister(section.Id);
            if (!wasAdmin)
                admins.DeAdmin(session);
        });
        await pair.CleanReturnAsync();
    }

    [Reflect(false)]
    private sealed class TestSection : WGPlayerPanelSection
    {
        public const string SectionId = "WGTestSection";
        public const string Safe = "Safe";
        public const string Hard = "Hard";

        public readonly List<string> Ran = new();
        public bool Hidden;

        public override string Id => SectionId;
        public override LocId Name => "wg-player-panel-section-tools";
        public override string Icon => "toolbox";
        public override AdminFlags Flags => AdminFlags.Admin;
        public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

        public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
        {
            new(Safe, "wg-player-panel-use-tool", AdminFlags.Fun),
            new(Hard, "wg-player-panel-kick", AdminFlags.Fun) { Warning = "wg-player-panel-kick-warning" },
        };

        public override bool Applies(WGPlayerPanelSubject subject) => !Hidden;

        public override WGPlayerPanelData? GetData(WGPlayerPanelRequest request, object? loaded) => null;

        public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
        {
            Ran.Add(action);
            return WGPlayerPanelResult.Ok((args as WGPlayerPanelTextArgs)?.Text ?? string.Empty);
        }
    }

    [Reflect(false)]
    private sealed class TestControl : WGPlayerPanelSectionControl
    {
        public int Shown;
        public Button? Button;

        public override string Id => TestSection.SectionId;

        protected override void Build()
        {
            Button = ActionButton(TestSection.Safe);
            AddChild(Button);
        }

        protected override void Show(WGPlayerPanelData data)
        {
            Shown++;
        }
    }
}
