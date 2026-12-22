#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._WG.Augments.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Server._WG.Augments;
using Content.Server._WG.BankLedger;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Biotype;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// Bought augments are only sold by an explicit sale. Report 2470: one lobby save came in without three arm and hand
/// implants, and the server sold them for half their price.
/// </summary>
[TestFixture]
[TestOf(typeof(ServerPreferencesManager))]
public sealed class AugmentKeepOwnedTest
{
    private const int Balance = 1000;

    private static readonly ProtoId<WGAugmentPrototype> Smartlink = "WGAugmentLeftSmartlink";
    private static readonly ProtoId<WGAugmentPrototype> ToolArm = "WGAugmentLeftToolArm";
    private static readonly ProtoId<WGAugmentPrototype> Blade = "WGAugmentRightMantisBlade";
    private static readonly ProtoId<WGAugmentPrototype>[] Bought = { Smartlink, ToolArm, Blade };

    /// <summary>The character of the report: all three need a synthetic limb, which this body has of its own.</summary>
    private static HumanoidCharacterProfile Character()
    {
        return HumanoidCharacterProfile.DefaultWithSpecies("Avali")
            .WithBiotype(WGBiotype.Synthetic)
            .WithBankBalance(Balance)
            .WithAugmentImplants(Bought.Select(id => new WGAugmentPick(id)))
            .WithAugmentUnlocks(Bought);
    }

    /// <summary>A biotype clicked in the creator takes the implants off; saved like that, all three stay owned.</summary>
    [Test]
    public async Task UnfittedImplantsAreNotSold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = client.ResolveDependency<IClientPreferencesManager>();
        var states = client.ResolveDependency<IStateManager>();

        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, slot, Character()));
        await PoolManager.WaitUntil(server, () => save.IsCompleted, 300);
        await save;
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(20);

        HumanoidProfileEditor editor = default!;
        await client.WaitAssertion(() =>
        {
            var lobby = ((LobbyState) states.CurrentState).Lobby!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            editor = Descendants(lobby).OfType<HumanoidProfileEditor>().Single();
            Assert.That(editor.Profile!.AugmentImplants.Select(i => i.Augment), Is.EquivalentTo(Bought), "Loading the character took implants off.");
        });
        await pair.RunTicksSync(5);

        // Made organic, the arms can't hold them. The creator still lists them as owned.
        await client.WaitAssertion(() =>
        {
            var organic = editor.FindControl<BoxContainer>("BiotypeSwitch").Children.OfType<ContainerButton>()
                .Single(b => b.Name == $"Biotype{WGBiotype.Organic}");
            Press(organic);
            Assert.That(editor.Profile!.Biotype, Is.EqualTo(WGBiotype.Organic));
            Assert.That(editor.Profile!.AugmentImplants, Is.Empty);
            Assert.That(editor.Profile!.AugmentSales, Is.Empty);

            var augments = editor.FindControl<WGAugmentEditor>("AugmentEditor");
            Assert.That(Descendants(augments).OfType<Button>().Count(b => b.Text == Loc.GetString("wg-augments-sell")), Is.EqualTo(3));

            clientPrefs.UpdateCharacter(editor.Profile!, slot);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().Biotype, Is.EqualTo(WGBiotype.Organic), "The save didn't arrive.");
            Assert.That(Stored().AugmentImplants, Is.Empty);
            Assert.That(Stored().BankBalance, Is.EqualTo(Balance), "Implants the character couldn't wear were sold.");
            Assert.That(Stored().AugmentUnlocks, Is.EquivalentTo(Bought));
        });

        // Synthetic again, they go back in for nothing.
        await client.WaitPost(() =>
        {
            var again = (HumanoidCharacterProfile) clientPrefs.Preferences!.Characters[slot];
            clientPrefs.UpdateCharacter(again.WithBiotype(WGBiotype.Synthetic).WithAugmentImplants(Bought.Select(id => new WGAugmentPick(id))), slot);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().AugmentImplants.Select(i => i.Augment), Is.EquivalentTo(Bought));
            Assert.That(Stored().BankBalance, Is.EqualTo(Balance));
        });

        // The one the player sells is sold, and only that one.
        await client.WaitPost(() =>
        {
            var mine = (HumanoidCharacterProfile) clientPrefs.Preferences!.Characters[slot];
            var left = mine.AugmentImplants.Where(i => i.Augment != Blade);
            clientPrefs.UpdateCharacter(WGAugmentRules.Edit(mine, mine.Augments, left, client.ProtoMan, client.ResolveDependency<IComponentFactory>()), slot);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().AugmentUnlocks, Is.EquivalentTo(new[] { Smartlink, ToolArm }));
            Assert.That(Stored().BankBalance, Is.EqualTo(Balance + WGAugmentRules.Refund(server.ProtoMan.Index(Blade))));
            Assert.That(Stored().AugmentSales, Is.Empty, "The sale stayed on the profile.");
        });

        // The bank ledger has the sale, once it is saved.
        Task flush = default!;
        await server.WaitPost(() => flush = server.System<WGBankLedgerSystem>().FlushAsync());
        await PoolManager.WaitUntil(server, () => flush.IsCompleted, 300);
        var ledger = await server.ResolveDependency<IServerDbManager>().GetBankLedgerAsync(user.UserId, slot, 1);
        Assert.That(ledger, Has.Count.EqualTo(1));
        Assert.That((WGBankLedgerKind) ledger[0].Kind, Is.EqualTo(WGBankLedgerKind.Cyberware));
        Assert.That(ledger[0].Amount, Is.EqualTo(WGAugmentRules.Refund(server.ProtoMan.Index(Blade))));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An owned implant taken off in the creator during the round without selling it is kept at the end while it is still
    /// in the body, and lost once it isn't.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task UnpickedHardwareInTheBodyIsKept(bool carried)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var augments = server.System<WGAugmentSystem>();
        var states = client.ResolveDependency<IStateManager>();
        var map = await pair.CreateTestMap();

        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
        const int slot = 0;
        ProtoId<WGAugmentPrototype> eyes = "WGAugmentCyberEyes";
        var picked = new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Eyes] = new(eyes, null) };

        async Task Run(Func<Task?> operation)
        {
            Task? task = null;
            await server.WaitPost(() => task = operation());
            if (task == null)
                return;
            await PoolManager.WaitUntil(server, () => task.IsCompleted, 300);
            await task;
        }

        var bought = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(Balance)
            .WithAugments(picked).WithAugmentUnlocks(new[] { eyes });
        await Run(() => prefs.SetProfile(user, slot, bought));

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (carried)
            {
                var ev = new WGApplyAugmentsEvent(bought);
                entities.EventBus.RaiseLocalEvent(mob, ref ev);
            }

            augments.MarkPaid(mob, bought, new WGAugmentOwner(user, slot));
        });
        await Run(() => prefs.SetProfile(user, slot, bought.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>()), authoritative: false));
        await Run(() => augments.SaveBody(user, new WGAugmentSystem.PlayedCharacter(slot, EntityUid.Invalid, mob, new(picked), new()), mob));
        await server.WaitAssertion(() =>
        {
            var stored = (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];
            Assert.That(stored.Augments, Is.Empty);
            Assert.That(stored.BankBalance, Is.EqualTo(Balance));
            Assert.That(stored.AugmentUnlocks, Has.Count.EqualTo(carried ? 1 : 0));
            entities.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Raises a button's press the way a click does, wherever its tab is.</summary>
    private static void Press(BaseButton button)
    {
        var pressed = (Action<BaseButton.ButtonEventArgs>?) typeof(BaseButton)
            .GetField(nameof(BaseButton.OnPressed), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        pressed!.Invoke(new BaseButton.ButtonEventArgs(button,
            new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default)));
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        return root.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}
