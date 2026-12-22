#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.Server._NF.Bank;
using Content.Server._WG.Bench;
using Content.Server._WG.StationRoles;
using Content.Server.Afk;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.StationRoles;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.InRoundCreator;

/// <summary>Saving a character that isn't the selected one leaves the selected one selected, on the server and the client.</summary>
[TestFixture]
[TestOf(typeof(ServerPreferencesManager))]
public sealed class SavedCharacterSelectionTest
{
    private static readonly ProtoId<WGStationSalaryPrototype> Deputy = "Deputy";

    /// <summary>Records what the bank announces.</summary>
    private sealed class BankAnnouncementTestSystem : EntitySystem
    {
        public readonly List<int> Balances = new();
        public readonly List<int> Gains = new();

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<BalanceChangedEvent>(ev => Balances.Add(ev.Amount));
            SubscribeLocalEvent<WGBankGainEvent>(ev => Gains.Add(ev.Amount));
        }
    }

    /// <summary>Deposits, a salary and a withdrawal reach another character's account, and later payments stay with the selected one.</summary>
    [Test]
    public async Task DepositKeepsTheSelectedCharacter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var user = session.UserId;
        var bank = server.System<BankSystem>();
        var salaries = server.System<WGStationSalarySystem>();
        var announced = server.System<BankAnnouncementTestSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        HumanoidCharacterProfile Character(int slot) => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        var selected = prefs.GetPreferences(user).SelectedCharacterIndex;
        var other = prefs.GetPreferences(user).Characters.Keys.Max() + 1;
        var original = Character(selected);
        var wage = server.ProtoMan.Index(Deputy).Wage / 4;
        var body = EntityUid.Invalid;

        void AssertSelected(string message) =>
            Assert.That(prefs.GetPreferences(user).SelectedCharacterIndex, Is.EqualTo(selected), message);

        await server.WaitAssertion(() =>
        {
            prefs.SetProfile(user, selected, original.WithBankBalance(1000)).Wait();
            prefs.SetProfile(user, other, original.WithName("Alex Morgan").WithBankBalance(500)).Wait();
            AssertSelected("Saving a second character selected it.");

            body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EnsureComponent<BankAccountComponent>(body);
            server.PlayerMan.SetAttachedEntity(session, body);
            announced.Balances.Clear();
            announced.Gains.Clear();

            Assert.That(bank.TryBankDeposit(session, prefs.GetPreferences(user), Character(other), 50, out var balance), Is.True);
            Assert.That(balance, Is.EqualTo(550));
            Assert.That(Character(other).BankBalance, Is.EqualTo(550));
            AssertSelected("A deposit selected the character it paid.");

            Assert.That(bank.TryBankWithdraw(session, prefs.GetPreferences(user), Character(other), 25, out _), Is.True);
            Assert.That(Character(other).BankBalance, Is.EqualTo(525));
            AssertSelected("A withdrawal selected the character it charged.");

            // The body was spawned as the other character, so its salary goes there.
            salaries.AssignRole(body, session, Deputy, other);
            server.ResolveDependency<IAfkManager>().PlayerDidAction(session);
            salaries.SampleDuty(WGStationSalarySystem.PaySeconds);
            Assert.That(Character(other).BankBalance, Is.EqualTo(525 + wage));
            AssertSelected("A salary selected the character it paid.");
            entMan.RemoveComponent<WGStationRoleComponent>(body);
            Assert.That(announced.Balances, Is.Empty, "Another character's balance was announced as the selected one's.");
            Assert.That(announced.Gains, Is.EqualTo(new[] { 50, wage }));
        });

        Task<bool> offline = default!;
        await server.WaitPost(() => offline = bank.TryBankDepositOffline(user, prefs.GetPreferences(user), Character(other), 10));
        await PoolManager.WaitUntil(server, () => offline.IsCompleted, 300);
        Assert.That(await offline, Is.True);

        await server.WaitAssertion(() =>
        {
            Assert.That(Character(other).BankBalance, Is.EqualTo(535 + wage));
            AssertSelected("An offline deposit selected the character it paid.");

            // What the player pays next comes out of the selected character's account.
            Assert.That(bank.TryBankWithdraw(body, 100), Is.True);
            Assert.That(Character(selected).BankBalance, Is.EqualTo(900));
            Assert.That(Character(other).BankBalance, Is.EqualTo(535 + wage));
            Assert.That(announced.Balances, Is.EqualTo(new[] { 900 }));
            prefs.ResendPreferences(user);
        });

        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var seen = clientPrefs.Preferences!;
            Assert.That(seen.SelectedCharacterIndex, Is.EqualTo(selected), "The client was switched to the character that was paid.");
            Assert.That(((HumanoidCharacterProfile) seen.Characters[other]).BankBalance, Is.EqualTo(535 + wage));
            Assert.That(((HumanoidCharacterProfile) seen.Characters[selected]).BankBalance, Is.EqualTo(900));
            clientPrefs.DeleteCharacter(other);
        });

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(session, null);
            prefs.SetProfile(user, selected, original).Wait();
        });
        await PoolManager.WaitUntil(server, () => !prefs.GetPreferences(user).Characters.ContainsKey(other), 120);
        await pair.CleanReturnAsync();
    }

    /// <summary>A character made in the lobby isn't selected until the player picks it.</summary>
    [Test]
    public async Task NewCharacterIsNotSelected()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        var selected = prefs.GetPreferences(user).SelectedCharacterIndex;
        var made = -1;

        await pair.Client.WaitPost(() =>
        {
            var before = clientPrefs.Preferences!.Characters.Keys.ToHashSet();
            clientPrefs.CreateCharacter(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithName("Alex Morgan"));
            made = clientPrefs.Preferences!.Characters.Keys.Single(slot => !before.Contains(slot));
        });
        await PoolManager.WaitUntil(server, () => prefs.GetPreferences(user).Characters.ContainsKey(made), 120);
        Assert.That(prefs.GetPreferences(user).SelectedCharacterIndex, Is.EqualTo(selected));
        Assert.That(clientPrefs.Preferences!.SelectedCharacterIndex, Is.EqualTo(selected));

        await pair.Client.WaitPost(() => clientPrefs.SelectCharacter(made));
        await PoolManager.WaitUntil(server, () => prefs.GetPreferences(user).SelectedCharacterIndex == made, 120);

        await pair.Client.WaitPost(() =>
        {
            clientPrefs.SelectCharacter(selected);
            clientPrefs.DeleteCharacter(made);
        });
        await PoolManager.WaitUntil(server, () => !prefs.GetPreferences(user).Characters.ContainsKey(made), 120);
        Assert.That(prefs.GetPreferences(user).SelectedCharacterIndex, Is.EqualTo(selected));
        await pair.CleanReturnAsync();
    }

    /// <summary>A character made and picked while a contract payment is being saved is selected once the payment is through.</summary>
    [Test]
    public async Task PickWaitsForAPendingPayment()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        var saving = (Dictionary<NetUserId, Task>) typeof(BankSystem)
            .GetField("_saving", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.System<BankSystem>())!;
        var selected = prefs.GetPreferences(user).SelectedCharacterIndex;
        var payment = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = -1;

        await server.WaitPost(() => saving[user] = payment.Task);
        try
        {
            await pair.Client.WaitPost(() =>
            {
                var before = clientPrefs.Preferences!.Characters.Keys.ToHashSet();
                clientPrefs.CreateCharacter(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithName("Alex Morgan"));
                made = clientPrefs.Preferences!.Characters.Keys.Single(slot => !before.Contains(slot));
                clientPrefs.SelectCharacter(made);
            });
            await pair.RunTicksSync(10);
            Assert.That(prefs.GetPreferences(user).Characters.ContainsKey(made), Is.False, "The save didn't wait for the payment.");
        }
        finally
        {
            await server.WaitPost(() =>
            {
                saving.Remove(user);
                payment.SetResult();
            });
        }

        await PoolManager.WaitUntil(server, () => prefs.GetPreferences(user).SelectedCharacterIndex == made, 120);

        await pair.Client.WaitPost(() =>
        {
            clientPrefs.SelectCharacter(selected);
            clientPrefs.DeleteCharacter(made);
        });
        await PoolManager.WaitUntil(server, () => !prefs.GetPreferences(user).Characters.ContainsKey(made), 120);
        await pair.CleanReturnAsync();
    }
}
