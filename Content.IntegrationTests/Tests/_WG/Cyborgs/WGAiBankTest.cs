#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Bank;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Drydock;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI pays from its player's selected character, only while that player is in it, and never at a shipyard.</summary>
[TestFixture]
public sealed class WGAiBankTest
{
    [Test]
    public async Task AiPaysFromItsPlayersAccountTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var bank = entMan.System<BankSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        int Account() => ((HumanoidCharacterProfile) prefs.GetPreferences(session.UserId).SelectedCharacter).BankBalance;

        EntityUid brain = default, borg = default;
        await server.WaitPost(() =>
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            borg = entMan.SpawnAttachedTo("BorgChassisEngineer", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            entMan.EnsureComponent<Content.Shared._CorvaxNext.Silicons.Borgs.Components.AiRemoteControllerComponent>(borg);

            Assert.That(bank.TryBankWithdraw(brain, 1), Is.False, "An AI without a player paid from an account.");
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, brain);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(brain));
            Assert.That(bank.TryBankDeposit(brain, 1000, tax: false), Is.True);
            var before = Account();
            Assert.That(bank.TryBankWithdraw(brain, 100), Is.True, "An AI can't pay from its player's account.");
            Assert.That(Account(), Is.EqualTo(before - 100));

            // No shipyard opens for it, and one that takes an AI still sells it nothing.
            var ui = entMan.System<SharedUserInterfaceSystem>();
            var shipyard = entMan.SpawnAttachedTo("ComputerShipyard", map.GridCoords);
            ui.OpenUi(shipyard, ShipyardConsoleUiKey.Shipyard, brain);
            Assert.That(ui.IsUiOpen(shipyard, ShipyardConsoleUiKey.Shipyard, brain), Is.False, "An AI opened a shipyard console.");
            entMan.EnsureComponent<StationAiWhitelistComponent>(shipyard);
            AssertShipyardRefuses(server, shipyard, brain);
            entMan.DeleteEntity(shipyard);

            // Out in a borg the same player pays, and the empty core pays nothing.
            entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(borg));
            var stationAi = entMan.System<SharedStationAiSystem>();
            Assert.That(stationAi.WGBodyOf(brain), Is.EqualTo(borg));
            Assert.That(stationAi.WGAiIn(borg), Is.EqualTo(brain));
            var before = Account();
            Assert.That(bank.TryBankWithdraw(borg, 100), Is.True);
            Assert.That(Account(), Is.EqualTo(before - 100));
            Assert.That(bank.TryBankWithdraw(brain, 100), Is.False, "A core whose player is out in a borg paid.");
            AssertShipyardRefuses(server, entMan.SpawnAttachedTo("ComputerShipyard", map.GridCoords), borg);

            // A refund goes to the player who paid, whoever is in the core by then.
            var drydock = entMan.System<WGDrydockSystem>();
            var character = drydock.CharacterOf(session.UserId);
            before = Account();
            drydock.RefundPayer(new WGDrydockJobComponent { Payer = brain, PayerUser = session.UserId, PayerCharacter = character }, 50);
            Assert.That(Account(), Is.EqualTo(before + 50), "The player who paid never got the refund.");
            var other = new NetUserId(Guid.NewGuid());
            drydock.RefundPayer(new WGDrydockJobComponent { Payer = borg, PayerUser = other, PayerCharacter = character }, 50);
            Assert.That(Account(), Is.EqualTo(before + 50), "Someone else's refund went to whoever is in the body now.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A refund goes to the character that paid while its player has another selected, and that one stays selected.</summary>
    [Test]
    public async Task RefundGoesToTheCharacterThatPaidTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var user = session.UserId;
        var drydock = entMan.System<WGDrydockSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        HumanoidCharacterProfile Character(int slot) => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        var played = prefs.GetPreferences(user).SelectedCharacterIndex;
        var paid = played + 1;
        await server.WaitAssertion(() =>
        {
            Assert.That(prefs.GetPreferences(user).Characters.ContainsKey(paid), Is.False);
            var balance = Character(played).BankBalance;
            prefs.SetProfile(user, paid, Character(played).WithName("Alex Morgan").WithBankBalance(500)).Wait();
            Assert.That(drydock.CharacterOf(user)?.Slot, Is.EqualTo(played));
            var job = new WGDrydockJobComponent { PayerUser = user, PayerCharacter = (paid, "Alex Morgan") };

            // The body being played has an account too, so a refund that went by the body would land in it.
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EnsureComponent<BankAccountComponent>(body);
            server.PlayerMan.SetAttachedEntity(session, body);

            drydock.RefundPayer(job, 50);
            Assert.That(Character(paid).BankBalance, Is.EqualTo(550), "The character that paid never got the refund.");
            Assert.That(Character(played).BankBalance, Is.EqualTo(balance), "The refund went to the character played later.");
            Assert.That(prefs.GetPreferences(user).SelectedCharacterIndex, Is.EqualTo(played), "The refund changed which character is selected.");

            // Another character in the slot of the one that paid gets nothing.
            job.PayerCharacter = (paid, "Nobody Anymore");
            drydock.RefundPayer(job, 50);
            Assert.That(Character(paid).BankBalance, Is.EqualTo(550));

            server.PlayerMan.SetAttachedEntity(session, null);
            prefs.ResendPreferences(user);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => clientPrefs.DeleteCharacter(paid));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(prefs.GetPreferences(user).Characters.ContainsKey(paid), Is.False));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A refund made while the bank saves another payment of the player waits for it. With deposits off none is paid, also
    /// to a character that isn't selected.
    /// </summary>
    [Test]
    public async Task RefundWaitsForTheBankTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var drydock = server.EntMan.System<WGDrydockSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var saving = (Dictionary<NetUserId, Task>) typeof(BankSystem)
            .GetField("_saving", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.EntMan.System<BankSystem>())!;
        int Account() => ((HumanoidCharacterProfile) prefs.GetPreferences(user).SelectedCharacter).BankBalance;

        var job = new WGDrydockJobComponent();
        var before = 0;
        await server.WaitAssertion(() =>
        {
            // Without a body the refund goes by the session, as one to a character that isn't being played.
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            job.PayerUser = user;
            job.PayerCharacter = drydock.CharacterOf(user);
            before = Account();

            server.CfgMan.SetCVar(MonoCVars.DepositEnabled, false);
            Assert.That(drydock.RefundPayer(job, 30), Is.EqualTo(WGDrydockRefund.Lost), "A refund was paid with deposits off.");
            server.CfgMan.SetCVar(MonoCVars.DepositEnabled, true);
            Assert.That(job.RefundLost, Is.EqualTo(30));

            saving[user] = Task.CompletedTask;
            Assert.That(drydock.RefundPayer(job, 50), Is.EqualTo(WGDrydockRefund.Waiting));
            Assert.That(job.RefundWaiting, Is.EqualTo(50));
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(Account(), Is.EqualTo(before), "A refund was paid while the bank was busy.");
            Assert.That(job.RefundWaiting, Is.EqualTo(50));
            saving.Remove(user);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(Account(), Is.EqualTo(before + 50), "The refund wasn't paid once, after the bank was free.");
            Assert.That(job.RefundWaiting, Is.Zero);
            Assert.That(job.RefundLost, Is.EqualTo(30));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Asks a shipyard console to sell and to buy a ship, past its window's own checks.</summary>
    private static void AssertShipyardRefuses(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid console, EntityUid customer)
    {
        var shipyards = server.EntMan.System<ShipyardSystem>();
        var refusal = server.ResolveDependency<ILocalizationManager>().GetString("wg-ai-shipyard-refused");

        shipyards.LastConsolePopup = null;
        server.EntMan.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage("Kobold")
        {
            Actor = customer,
            UiKey = ShipyardConsoleUiKey.Shipyard,
        });
        Assert.That(shipyards.LastConsolePopup, Is.EqualTo(refusal), "A shipyard didn't turn an AI away from a purchase.");

        shipyards.LastConsolePopup = null;
        server.EntMan.EventBus.RaiseLocalEvent(console, new ShipyardConsoleSellMessage { Actor = customer, UiKey = ShipyardConsoleUiKey.Shipyard });
        Assert.That(shipyards.LastConsolePopup, Is.EqualTo(refusal), "A shipyard didn't turn an AI away from a sale.");
    }
}
