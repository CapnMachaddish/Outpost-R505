#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._NF.Bank.UI;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._NF.Bank;
using Content.Server._WG.Augments;
using Content.Server._WG.BioAugments;
using Content.Server._WG.ProfileSaves;
using Content.Server.Database;
using Content.Server.Power.Components;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BioAugments;
using Content.Shared.Cargo.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.BioAugments;

/// <summary>Exercise the personal ATM message, private balance and physical payout together.</summary>
[TestFixture]
[TestOf(typeof(WGBioAugmentSystem))]
public sealed class ChemicalWithdrawalTest
{
    /// <summary>Hold the real write queue so the synchronous test database exposes the pending operation.</summary>
    private static void WhileWritesBlocked(IServerDbManager db, NetUserId user, Action action)
    {
        var field = typeof(ServerDbManager).GetField("_wgProfileWrites", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var queue = (WGUserWriteQueue) field.GetValue(db)!;
        var release = new TaskCompletionSource();
        _ = queue.Run(user, () => release.Task);
        try
        {
            action();
        }
        finally
        {
            release.SetResult();
        }
    }

    [Test]
    public async Task PendingPaymentRejectsChemicalTransfers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var user = pair.Player!.UserId;
        var other = new NetUserId(Guid.NewGuid());
        var initial = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBioAugments("", 500);
        await db.InitPrefsAsync(other, initial.WithBankBalance(0), default);
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0, initial.WithBankBalance(10000)));
        await save;
        Task<bool> payment = default!;
        Task<bool> debit = default!;
        Task<bool> credit = default!;
        await server.WaitAssertion(() => WhileWritesBlocked(db, user, () =>
        {
            payment = server.System<BankSystem>().PayVipers(new[]
            {
                new WGVgPayment(user, 0, -1000, 10000),
                new WGVgPayment(other, 0, 1000, 0),
            }, true);
            Assert.That(payment.IsCompleted, Is.False);
            var profile = (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
            debit = prefs.TryChangeChemicalBalance(user, 0, profile, WGBankedChemical.BlackGoo, -100);
            credit = prefs.TryChangeChemicalBalance(user, 0, profile, WGBankedChemical.BlackGoo, 100);
            Assert.That(debit.IsCompletedSuccessfully && credit.IsCompletedSuccessfully, Is.True);
        }));
        Assert.That(await debit, Is.False);
        Assert.That(await credit, Is.False);
        await PoolManager.WaitUntil(server, () => payment.IsCompleted);
        Assert.That(await payment, Is.True);
        var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
        Assert.That(stored.BankBalance, Is.EqualTo(9000));
        Assert.That(stored.BankedGoo, Is.EqualTo(500));
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ReloadWaitsForWithdrawalAndDeliveryFollowsBody(bool reconnect)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var player = pair.Player!;
        var user = player.UserId;
        var initial = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBioAugments("", 1000);
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0, initial));
        await save;
        var destination = map.GridCoords.Offset(new Vector2(3, 0));
        Task reload = default!;
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(player, mob);
            server.System<WGAugmentSystem>().Track(user, new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(), new()));
            var atm = em.SpawnAttachedTo("ComputerBankATM", map.GridCoords);
            em.GetComponent<ApcPowerReceiverComponent>(atm).Powered = true;
            WhileWritesBlocked(db, user, () =>
            {
                em.EventBus.RaiseLocalEvent(atm,
                    new WGWithdrawChemicalMessage("WGBlackGoo", 100) { UiKey = BankATMMenuUiKey.ATM, Actor = mob });
                em.System<SharedTransformSystem>().SetCoordinates(mob, destination);
                if (reconnect)
                {
                    prefs.OnClientDisconnected(player);
                    reload = prefs.LoadData(player, default);
                }
                else
                    reload = prefs.RefreshPreferencesAsync(player, default);
                Assert.That(reload.IsCompleted, Is.False);
            });
        });
        await PoolManager.WaitUntil(server, () => reload.IsCompleted);
        await reload;
        Task<bool> second = default!;
        await server.WaitAssertion(() =>
        {
            if (reconnect)
                prefs.FinishLoad(player);
            var stored = (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
            Assert.That(stored.BankedGoo, Is.EqualTo(900));
            var output = em.EntityQuery<MetaDataComponent>().Single(m => m.EntityPrototype?.ID == "LargeBeaker").Owner;
            Assert.That(em.GetComponent<TransformComponent>(output).Coordinates, Is.EqualTo(destination));
            second = prefs.TryChangeChemicalBalance(user, 0, stored, WGBankedChemical.BlackGoo, -100);
        });
        Assert.That(await second, Is.True);
        var saved = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
        Assert.That(saved.BankedGoo, Is.EqualTo(800));
        await pair.CleanReturnAsync();
    }

    [TestCase("ComputerBankATM", 119, "LargeBeaker", "beaker")]
    [TestCase("ComputerBankATM", 120, "LargeBeaker", "beaker")]
    [TestCase("ComputerWithdrawBankATM", 121, "MetalBarrelBlack", "tank")]
    [TestCase("ComputerBankATM", 1000, "MetalBarrelBlack", "tank")]
    [TestCase("ComputerBankATM", 500, "MetalBarrelBlack", "tank", 1)]
    [TestCase("ComputerWithdrawBankATM", 1, "LargeBeaker", "beaker", 1)]
    public async Task WithdrawFromAtm(string prototype, int amount, string vessel, string solution, int rowIndex = 0)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = (pair.Server, pair.Client);
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var player = pair.Player!;
        var user = player.UserId;
        var chemical = WGBankedChemical.All[rowIndex];
        var initial = chemical.WithBalance(HumanoidCharacterProfile.DefaultWithSpecies("Human"), 1000);
        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
        Task save = Task.CompletedTask;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0, initial));
        await save;
        EntityUid atm = default;
        EntityUid mob = default;
        Task<bool> stale = default!;
        await server.WaitAssertion(() =>
        {
            mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            em.EnsureComponent<BankAccountComponent>(mob);
            server.PlayerMan.SetAttachedEntity(player, mob);
            server.System<WGAugmentSystem>().Track(user, new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(), new()));
            prefs.ResendPreferences(user);
            atm = em.SpawnAttachedTo(prototype, map.GridCoords);
            var power = em.GetComponent<ApcPowerReceiverComponent>(atm);
            void Request(string id, int units) => em.EventBus.RaiseLocalEvent(atm,
                new WGWithdrawChemicalMessage(id, units) { UiKey = BankATMMenuUiKey.ATM, Actor = mob });
            power.Powered = false;
            Request("WGBlackGoo", 1);
            power.NeedsPower = false;
            power.Powered = true;
            Request("Water", 1);
            Request("WGBlackGoo", 0);
            Request("WGBlackGoo", -1);
            Request("WGBlackGoo", 1001);
            stale = prefs.TryChangeChemicalBalance(user, 0, Stored().WithName("Stale"), WGBankedChemical.BlackGoo, -1);
            Assert.That(chemical.Balance(Stored()), Is.EqualTo(1000));
        });
        Assert.That(await stale, Is.False);
        await pair.RunTicksSync(10);
        await server.WaitPost(() => em.System<SharedUserInterfaceSystem>().OpenUi(atm, BankATMMenuUiKey.ATM, mob));
        await pair.RunTicksSync(20);
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        BoxContainer Reserves() => ui.WindowRoot.Children.Single(c => c is BankATMMenu or WithdrawBankATMMenu)
            .FindControl<BoxContainer>("ChemicalReserves");
        await client.WaitAssertion(() =>
        {
            var rows = Reserves().Children.OfType<BoxContainer>().ToList();
            Assert.That(rows, Has.Count.EqualTo(WGBankedChemical.All.Count));
            var row = rows[rowIndex];
            var edit = row.Children.OfType<LineEdit>().Single();
            var button = row.Children.OfType<Button>().Single();
            edit.SetText("1001", true);
            Assert.That(button.Disabled, Is.True);
            edit.SetText(amount.ToString(), true);
            Assert.That(button.Disabled, Is.False);
            WGButtonTestInput.Click(button);
            Assert.That(button.Disabled, Is.True);
        });
        await pair.RunTicksSync(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(chemical.Balance(Stored()), Is.EqualTo(1000 - amount));
            var output = em.EntityQuery<MetaDataComponent>().Single(m => m.EntityPrototype?.ID == vessel).Owner;
            Assert.That(em.GetComponent<TransformComponent>(output).MapID, Is.EqualTo(map.MapId));
            Assert.That(em.GetComponent<StaticPriceComponent>(output).Price, Is.Zero);
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(output, solution, out _, out var liquid), Is.True);
            Assert.That(liquid!.Volume, Is.EqualTo(FixedPoint2.New(amount)));
            Assert.That(liquid.GetTotalPrototypeQuantity(chemical.Reagent), Is.EqualTo(liquid.Volume));
        });
        Label label = default!;
        await client.WaitAssertion(() =>
        {
            label = Reserves().Children.OfType<Label>().ElementAt(rowIndex);
            var rows = Reserves().Children.OfType<BoxContainer>().ToList();
            Assert.That(rows, Has.Count.EqualTo(WGBankedChemical.All.Count));
            var row = rows[rowIndex];
            row.Children.OfType<LineEdit>().Single().SetText((1001 - amount).ToString(), true);
            Assert.That(row.Children.OfType<Button>().Single().Disabled, Is.True, "The balance must refresh after payout.");
        });
        await server.WaitPost(() => em.System<SharedUserInterfaceSystem>().CloseUi(atm, BankATMMenuUiKey.ATM, mob));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(label.VisibleInTree, Is.False);
            label.Text = "closed";
        });
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(label.Text, Is.EqualTo("closed"), "A disposed ATM must stop refreshing."));
        await pair.CleanReturnAsync();
    }
}
