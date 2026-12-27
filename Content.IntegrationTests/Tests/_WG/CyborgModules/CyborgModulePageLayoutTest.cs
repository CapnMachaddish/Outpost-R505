#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CyborgModules;
using Content.Client._WG.InRoundCreator;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CyborgModules;

/// <summary>The Cyborg Modules page in the real character creator, at common window sizes.</summary>
[TestFixture]
[TestOf(typeof(WGCyborgModuleColumns))]
public sealed class CyborgModulePageLayoutTest
{
    private static readonly Vector2[] Windows = { new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440) };

    /// <summary>The creator in its own window during a round, from about the smallest one that is of use.</summary>
    private static readonly Vector2[] CreatorWindows = { new(1143, 744), new(1223, 783), new(1302, 822), new(1504, 902) };

    /// <summary>Under this page height the page as a whole scrolls.</summary>
    private const float ShortPage = 250;

    /// <summary>
    /// The page's blocks keep clear of each other and inside the page, with everything in them, and three modules, the
    /// whole bill and how a module is lost are in view without scrolling.
    /// </summary>
    [TestCase(1f)]
    [TestCase(1.25f)]
    public async Task NothingOverlapsTest(float scale)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        var oldScale = client.CfgMan.GetCVar(CVars.DisplayUIScale);
        var oldAuto = client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);

        try
        {
            LobbyGui lobby = default!;
            HumanoidProfileEditor creator = default!;
            WGCyborgModuleEditor editor = default!;
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                lobby = ((LobbyState) states.CurrentState).Lobby!;
                lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
                creator = Descendants(lobby).OfType<HumanoidProfileEditor>().Single();
                ShowAugments(creator);
                editor = Descendants(creator).OfType<WGCyborgModuleEditor>().Single();
            });
            await pair.RunTicksSync(5);
            await client.WaitPost(() => ShowModules(creator, editor));
            await pair.RunTicksSync(5);

            await client.WaitAssertion(() =>
            {
                Assert.That(editor.VisibleInTree, "The page isn't shown.");
                Assert.That(editor.UIScale, Is.EqualTo(scale).Within(0.01f));
                Assert.Multiple(() =>
                {
                    // Up and down again: at 1600 wide the shop is offered the width it had at 1280 in the other layout.
                    foreach (var window in Windows.Concat(Enumerable.Reverse(Windows)))
                    {
                        var size = window / scale;
                        lobby.Measure(size);
                        lobby.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                        Check(editor, $"{window} at {scale}");
                    }
                });
            });
        }
        finally
        {
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
            });
            await pair.RunTicksSync(3);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The same in the window a round opens the creator in, down to its smallest useful size. Its page starts right under
    /// the tabs, and in a window too low for three modules the bill still shows.
    /// </summary>
    [Test]
    public async Task InRoundWindowTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var oldScale = client.CfgMan.GetCVar(CVars.DisplayUIScale);
        var oldAuto = client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
        await PoolManager.WaitUntil(client, () => states.CurrentState is GameplayState, 600);
        await pair.RunTicksSync(20);

        InRoundCreatorWindow? window = null;
        try
        {
            HumanoidProfileEditor creator = default!;
            WGCyborgModuleEditor editor = default!;
            await client.WaitAssertion(() =>
            {
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                client.CfgMan.SetCVar(CVars.DisplayUIScale, 1f);
                ui.GetUIController<LobbyUIController>().OpenInRoundCharacterSetup();
                window = Descendants(ui.WindowRoot).OfType<InRoundCreatorWindow>().Single();
                window.SetSize = CreatorWindows[^1];
                creator = Descendants(window).OfType<HumanoidProfileEditor>().Single();
                ShowAugments(creator);
                editor = Descendants(creator).OfType<WGCyborgModuleEditor>().Single();
            });
            await pair.RunTicksSync(5);
            await client.WaitPost(() => ShowModules(creator, editor));

            foreach (var size in CreatorWindows.Concat(Enumerable.Reverse(CreatorWindows)))
            {
                await client.WaitPost(() => window!.SetSize = size);
                await pair.RunTicksSync(5);
                await client.WaitAssertion(() =>
                {
                    var strip = creator.FindControl<WrapContainer>("CreatorTabStrip");
                    var tabs = creator.FindControl<TabContainer>("TabContainer");
                    Assert.That(strip.VisibleInTree, "Precondition: the creator shows its own tabs, not the native ones.");
                    Assert.Multiple(() =>
                    {
                        Assert.That(tabs.GetChild(tabs.CurrentTab).GlobalRect.Top - strip.GlobalRect.Bottom, Is.LessThan(30),
                            $"{size}: there is an empty strip under the tabs.");
                        Assert.That(editor.Parent!.Height, Is.GreaterThanOrEqualTo(ShortPage), $"{size}: the page has no height.");
                        Check(editor, $"creator window {size}");
                    });
                });
            }

            await client.WaitPost(() => window!.SetSize = CreatorWindows[0] - new Vector2(0, 65));
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
                InsideDown(Descendants(editor).Single(control => control.VisibleInTree && control.Name == "BillBar"), editor.Parent!, "low window"));
        }
        finally
        {
            await client.WaitPost(() =>
            {
                window?.ForceClose();
                client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
            });
            await pair.RunTicksSync(3);
        }

        await pair.CleanReturnAsync();
    }

    private static void ShowAugments(HumanoidProfileEditor creator)
    {
        creator.FindControl<TabContainer>("TabContainer").CurrentTab = creator.FindControl<BoxContainer>("AugmentsTab").GetPositionInParent();
    }

    /// <summary>Opens the page with two modules owned, one of them switched off, and two being bought for less than they cost.</summary>
    private static void ShowModules(HumanoidProfileEditor creator, WGCyborgModuleEditor editor)
    {
        WGButtonTestInput.Click(Descendants(creator).OfType<Button>().Single(button => button.Text == Loc.GetString("wg-cyborg-modules-page")));
        ProtoId<WGCyborgModulePrototype>[] owned = ["WGCyborgModuleCable", "WGCyborgModuleJetpack"];
        ProtoId<WGCyborgModulePrototype>[] order = ["WGCyborgModuleAdvancedSurgery", "WGCyborgModuleAdvancedTreatment"];
        editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithBankBalance(1000)
            .WithCyborgModules(owned, [owned[0]])
            .WithCyborgModuleDraft([owned[0], .. order], order, []));
    }

    private static void Check(WGCyborgModuleEditor editor, string context)
    {
        var page = editor.Parent!;
        var panels = Descendants(editor)
            .Where(control => control.VisibleInTree && control.Name is "ShopPanel" or "ListPanel" or "BillPanel" or "BillBar")
            .ToArray();
        var bill = panels.Single(panel => panel.Name is "BillPanel" or "BillBar");
        Assert.That(panels, Has.Length.EqualTo(bill.Name == "BillBar" ? 2 : 3), context);

        // The page scrolls down, never sideways.
        InsideAcross(editor, page, context);
        foreach (var panel in panels)
        {
            Assert.That(panel.Width, Is.GreaterThan(200), $"{context}: {panel.Name} has no room.");
            InsideAcross(panel, page, context);
            InsideDown(panel, editor, context);
            foreach (var control in Contents(panel))
                InsideAcross(control, panel, context);
        }

        for (var i = 0; i < panels.Length; i++)
        {
            foreach (var other in panels.Skip(i + 1))
                Assert.That(Overlap(panels[i], other), Is.False, $"{context}: {panels[i].Name} and {other.Name} overlap.");
        }

        foreach (var control in Contents(bill))
            InsideDown(control, bill, context);

        if (page.Height < ShortPage)
            return;

        InsideDown(bill, page, context);
        Assert.That(Contents(bill).OfType<Label>().Any(label => label.Text == Loc.GetString("wg-augments-bill-total")), $"{context}: the bill has no total.");

        var rule = Descendants(editor).Single(control => control.VisibleInTree && control.Name == "LossRule");
        Assert.That(rule.Height, Is.GreaterThan(10), $"{context}: how a module is lost isn't shown.");
        InsideDown(rule, page, context);

        var scroll = Descendants(editor).Single(control => control.Name == "ModuleScroll");
        var cards = Descendants(scroll).Where(control => control.Name == "ModuleCard").Take(3).ToList();
        Assert.That(cards, Has.Count.EqualTo(3), context);
        InsideDown(scroll, page, context);
        foreach (var card in cards)
            InsideDown(card, scroll, context);
    }

    private static IEnumerable<Control> Contents(Control panel)
    {
        return Descendants(panel).Where(control => control.VisibleInTree && control is Label or RichTextLabel or BaseButton);
    }

    private static void InsideDown(Control inner, Control outer, string context)
    {
        Assert.That(inner.GlobalRect.Top, Is.GreaterThanOrEqualTo(outer.GlobalRect.Top - 1), $"{context}: {inner} {inner.Name} is above {outer.Name}.");
        Assert.That(inner.GlobalRect.Bottom, Is.LessThanOrEqualTo(outer.GlobalRect.Bottom + 1), $"{context}: {inner} {inner.Name} is below {outer.Name}.");
    }

    private static void InsideAcross(Control inner, Control outer, string context)
    {
        Assert.That(inner.GlobalRect.Left, Is.GreaterThanOrEqualTo(outer.GlobalRect.Left - 1), $"{context}: {inner} leaves {outer} on the left.");
        Assert.That(inner.GlobalRect.Right, Is.LessThanOrEqualTo(outer.GlobalRect.Right + 1), $"{context}: {inner} leaves {outer} on the right.");
    }

    private static bool Overlap(Control a, Control b)
    {
        var (first, second) = (a.GlobalRect, b.GlobalRect);
        return first.Left < second.Right - 1 && second.Left < first.Right - 1 && first.Top < second.Bottom - 1 && second.Top < first.Bottom - 1;
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}
