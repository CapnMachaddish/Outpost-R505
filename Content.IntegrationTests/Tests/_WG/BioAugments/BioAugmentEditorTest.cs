using System.Collections.Generic;
using System.Linq;
using Robust.Shared.Maths;
using Content.Client._WG.Augments.UI;
using Content.Client._WG.BioAugments;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._WG.Augments;
using Content.Server._WG.BioAugments;
using Content.Server.Preferences.Managers;
using Robust.Shared.GameObjects;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BioAugments;

/// <summary>Check the combined creator loadout and quote against real client prototypes.</summary>
[TestFixture]
[TestOf(typeof(WGAugmentEditor))]
public sealed class BioAugmentEditorTest
{
    private static IEnumerable<Control> Children(Control parent) =>
        parent.Children.SelectMany(child => new[] { child }.Concat(Children(child)));

    /// <summary>Buy two different mutations in successive saves using the lobby controls and real preferences messages.</summary>
    [Test]
    public async Task BuyAdditionalMutationInLobby()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0,
            HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(50000).WithBioAugments("", 60)));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(20);

        HumanoidProfileEditor profile = default!;
        WGAugmentEditor editor = default!;
        Button ButtonNamed(string key) => Children(editor).OfType<Button>().Single(b => b.Text == Loc.GetString(key));
        await client.WaitAssertion(() =>
        {
            var lobby = ((LobbyState) states.CurrentState).Lobby!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            profile = Children(lobby).OfType<HumanoidProfileEditor>().Single();
            Assert.That(profile.Profile?.BankedGoo, Is.EqualTo(60));
            profile.FindControl<TabContainer>("TabContainer").CurrentTab =
                profile.FindControl<BoxContainer>("AugmentsTab").GetPositionInParent();
            editor = profile.FindControl<WGAugmentEditor>("AugmentEditor");
        });
        await pair.RunTicksSync(5);
        await client.WaitPost(() => WGButtonTestInput.Click(ButtonNamed("wg-bio-tab")));
        for (var count = 1; count <= 2; count++)
        {
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
            {
                var card = Children(editor).OfType<WGAugmentRowButton>().First(b => b.ToggleMode && !b.Pressed);
                Assert.That(card.Disabled, Is.False);
                WGButtonTestInput.Click(card);
                Assert.That(profile.Profile!.BioOrder, Has.Count.EqualTo(1));
                var confirm = ButtonNamed("wg-augments-confirm");
                Assert.That(confirm.Disabled, Is.False);
                WGButtonTestInput.Click(confirm);
            });
            await pair.RunTicksSync(30);
            await client.WaitAssertion(() =>
            {
                Assert.That(profile.Profile!.BioOrder, Is.Empty);
                Assert.That(profile.Profile.BankedGoo, Is.EqualTo(60 - count * 30));
                Assert.That(profile.Profile.BankBalance, Is.EqualTo(50000 - count * 25000));
            });
            await server.WaitAssertion(() =>
            {
                var stored = (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
                var dna = WGBioReserve.Read(stored.BioAugments, server.ResolveDependency<IPrototypeManager>());
                Assert.That(dna.Stages, Has.Count.EqualTo(count));
            });
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>The Cyberware and Bioaugments buttons keep room for their text and stay apart, down to a window 1280 wide.</summary>
    [Test]
    public async Task ViewButtonsStayApart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);

        Control profile = default!;
        WGAugmentEditor editor = default!;
        await client.WaitPost(() =>
        {
            var lobby = ((LobbyState) states.CurrentState).Lobby!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var found = Children(lobby).OfType<HumanoidProfileEditor>().Single();
            found.FindControl<TabContainer>("TabContainer").CurrentTab =
                found.FindControl<BoxContainer>("AugmentsTab").GetPositionInParent();
            editor = found.FindControl<WGAugmentEditor>("AugmentEditor");
            profile = found;
        });

        // As the lobby lays it out, wide enough for three columns, then narrower. A window 1280 wide leaves the editor 888.
        foreach (var width in new[] { float.NaN, 1700f, 950f, 888f })
        {
            await client.WaitPost(() => profile.SetWidth = width);
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
            {
                var buttons = new[] { "wg-augments-cyberware", "wg-bio-tab" }
                    .Select(key => Children(editor).OfType<Button>().Single(button => button.Text == Loc.GetString(key)))
                    .ToList();
                var where = $"editor {profile.Width} wide";
                foreach (var button in buttons)
                {
                    var alone = new Button { Text = button.Text };
                    editor.AddChild(alone);
                    alone.Measure(Vector2Helpers.Infinity);
                    var needed = alone.DesiredSize.X;
                    alone.Orphan();
                    Assert.That(button.Width, Is.GreaterThanOrEqualTo(needed - 1), $"{button.Text} has no room for its text, {where}.");
                }

                var boxes = buttons.Select(button => UIBox2.FromDimensions(button.GlobalPosition, button.Size)).ToList();
                Assert.That(boxes[0].Right <= boxes[1].Left + 0.5f || boxes[0].Bottom <= boxes[1].Top + 0.5f, Is.True, $"The buttons overlap, {where}.");
            });
        }

        await client.WaitPost(() => profile.SetWidth = float.NaN);
        await pair.CleanReturnAsync();
    }
    [TestCase(0, "0")]
    [TestCase(1, "0.01")]
    [TestCase(13740 * WGBioReserve.Hundredth, "137.4")]
    [TestCase(13741 * WGBioReserve.Hundredth, "137.41")]
    [TestCase(WGBioReserve.Capacity, "150")]
    public void SerumReadoutUsesAtMostTwoDecimals(int fuel, string expected)
    {
        var reserve = new WGBioReserve { Fuel = fuel };
        Assert.That(reserve.DisplayUnits, Is.EqualTo(expected));
    }

    [Test]
    public void CylinderDistinguishesEmptyAndFullFromPartialAmounts()
    {
        Assert.That(WGBioOverlay.FilledRows(0), Is.Zero);
        Assert.That(WGBioOverlay.FilledRows(1), Is.EqualTo(1));
        Assert.That(WGBioOverlay.FilledRows(WGBioReserve.Capacity / 2), Is.EqualTo(22));
        Assert.That(WGBioOverlay.FilledRows(WGBioReserve.Capacity - 1), Is.EqualTo(43));
        Assert.That(WGBioOverlay.FilledRows(WGBioReserve.Capacity), Is.EqualTo(44));
    }

    [Test]
    public void CylinderClearsHorizontalAndVerticalActions()
    {
        var screen = new UIBox2(100, 50, 1300, 850);
        Assert.That(WGBioOverlay.GaugePosition(screen, new UIBox2(110, 60, 1270, 124), 1).Y, Is.EqualTo(134));
        Assert.That(WGBioOverlay.GaugePosition(screen, new UIBox2(110, 60, 950, 240), 1.5f).Y, Is.EqualTo(255));
        var column = WGBioOverlay.GaugePosition(screen, new UIBox2(110, 115, 176, 760), 1);
        Assert.That(column.X, Is.EqualTo(186));
        Assert.That(column.Y, Is.EqualTo(115));
        Assert.That(WGBioOverlay.GaugePosition(screen, null, 1).Y, Is.EqualTo(60));
    }

    [Test]
    public async Task EditorTracksOnlyTheDeployedSlotAndClearsTemporaryDna()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var player = pair.Player!;
        // The random account profile may be synthetic even when the spawned body is human.
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(player.UserId, 0,
            HumanoidCharacterProfile.DefaultWithSpecies("Human")));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        EntityUid mob = default;
        WGAugmentEditor editor = default!;
        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(player, mob);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            editor = new WGAugmentEditor();
            editor.SetBioSlot(0);
            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.That(editor.BioLocked, Is.False, "An attached entity alone is not a deployment.");
        });
        await server.WaitAssertion(() =>
        {
            server.System<WGAugmentSystem>().Track(player.UserId, new WGAugmentSystem.PlayedCharacter(
                0, EntityUid.Invalid, mob, new(), new()));
            Assert.That(server.System<WGBioAugmentSystem>().AdminEdit(mob,
                new WGBioEdit(WGBioCommand.Add, "WGSecondaryHeart", 1), false), Is.Null);
        });
        await pair.RunTicksSync(20);
        await client.WaitAssertion(() =>
        {
            editor.UpdateLiveBio();
            Assert.That(editor.BioLocked, Is.True);
            Assert.That(Children(editor).OfType<ProgressBar>().Any(), Is.True);
        });
        await server.WaitPost(() => server.System<WGBioAugmentSystem>().AdminEdit(mob,
            new WGBioEdit(WGBioCommand.Clear, "", 0), false));
        await pair.RunTicksSync(20);
        await client.WaitAssertion(() =>
        {
            editor.UpdateLiveBio();
            Assert.That(Children(editor).OfType<ProgressBar>().Any(), Is.False);
            Assert.That(editor.BioLocked, Is.True);
            editor.SetBioSlot(1);
            Assert.That(editor.BioLocked, Is.False);
            editor.Dispose();
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(player, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ActionTooltipsAndMutationReadout()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var proto = client.ResolveDependency<IPrototypeManager>();
            foreach (var power in new[] { "Spines", "Tendril" })
            foreach (var (suffix, bonus) in new[] { ("", 0), ("II", 2), ("III", 4) })
            {
                var range = (power == "Spines" ? 5 : 4) + bonus;
                var action = proto.Index<EntityPrototype>("WGActionBio" + power + suffix);
                Assert.That(action.Description, Does.Contain($"{range} tiles"), action.ID);
                Assert.That(action.Description, Does.Contain("Costs"), action.ID);
            }

            var list = new WGBioScanList();
            list.Populate(new Dictionary<string, int> { ["WGSpineGlands"] = 2 });
            Assert.That(list.Visible, Is.True);
            Assert.That(Children(list).OfType<Label>().Last().Text, Does.Contain("Spine glands").And.Contain("Stage 2"));
            list.Populate(null);
            Assert.That(list.Visible, Is.False);
            Assert.That(list.Children, Is.Empty);
            list.Dispose();
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FullSerumPreviewAndCompatibility()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var proto = client.ResolveDependency<IPrototypeManager>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(30000)
                .WithBioAugments("Bio:0:8:0:0:WGSecondaryHeart=2", 1001);
            Assert.That(profile.BankedGoo, Is.EqualTo(1000));
            Assert.That(profile.WithBioAugments("", -1).BankedGoo, Is.Zero);
            var editor = new WGAugmentEditor();
            editor.SetProfile(profile);
            Assert.That(Children(editor).OfType<ProgressBar>().Single().Value, Is.EqualTo(WGBioReserve.Capacity));
            var mutations = proto.EnumeratePrototypes<WGBioAugmentPrototype>().Count();
            Assert.That(Children(editor).OfType<WGAugmentRowButton>().Count(), Is.EqualTo(mutations + 1));
            Children(editor).OfType<WGAugmentDoll>().Single().Selected = (WGAugmentPlace) WGAugmentSlot.RightArm;
            var draft = profile.WithBioOrder(new() { ["WGSecondaryHeart"] = 3 });
            editor.SetProfile(draft);
            Assert.That(Children(editor).OfType<ProgressBar>().Single().Value, Is.EqualTo(WGBioReserve.Capacity));
            Assert.That(Children(editor).OfType<WGAugmentIcon>().Count(),
                Is.EqualTo(mutations + 1 + WGBankedChemical.All.Count));
            var elite = profile.WithBioAugments(profile.BioAugments, ichor: 500)
                .WithBioOrder(new() { ["WGChimeraCarapace"] = 3 });
            bool ConfirmDisabled() => Children(editor).OfType<Button>()
                .Single(button => button.Text == Loc.GetString("wg-augments-confirm")).Disabled;
            editor.SetProfile(elite.WithBioAugments(elite.BioAugments, ichor: 499).WithBioOrder(elite.BioOrder));
            Assert.That(ConfirmDisabled(), Is.True);
            editor.SetProfile(elite);
            Assert.That(ConfirmDisabled(), Is.False);
            var order = WGBioOrder.Quote(profile, proto);
            Assert.That(order, Is.Not.Null);
            Assert.That(order!.GooCost, Is.Zero);
            Assert.That(order.Reserve.EmptyTicks, Is.Zero);
            Assert.That(order.Reserve.Rate(proto), Is.EqualTo(15));
            var upgrade = WGBioOrder.Quote(draft, proto);
            Assert.That(upgrade!.GooCost, Is.EqualTo(150));
            Assert.That(upgrade.Reserve.Rate(proto), Is.EqualTo(40));
            Assert.That(profile.BioAugments, Is.EqualTo("Bio:0:8:0:0:WGSecondaryHeart=2"));
            var removal = WGBioOrder.Quote(profile.WithBioOrder(new() { ["WGSecondaryHeart"] = 0 }),
                proto);
            Assert.That(removal!.Reserve.Pack(), Is.Empty);
            Assert.That(removal.GooCost, Is.Zero);
            var arm = profile.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [WGAugmentSlot.LeftArm] = new("WGAugmentCyberLeftArm", "WGAugmentStyleCyborg"),
            }).WithBioOrder(new() { ["WGRegenerativeMycelium"] = 1 });
            Assert.That(WGBioOrder.Quote(arm, proto), Is.Null);
            Assert.That(WGBioOrder.Quote(profile.WithTraitPreference("PrybarProsthetics", proto), proto), Is.Null);
            Assert.That(WGBioOrder.Quote(HumanoidCharacterProfile.DefaultWithSpecies("IPC")
                .WithBioOrder(new() { ["WGSecondaryHeart"] = 1 }), proto), Is.Null);
        });
        await pair.CleanReturnAsync();
    }
}
