#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._NF.Bank;
using Content.Server._WG.Bench;
using Content.Server._WG.Drydock;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Bench;
using Content.Shared._WG.CCVar;
using Content.Shared.Paper;
using Content.Shared.Preferences;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Bench;

/// <summary>
/// A Bench ticket takes what the offender's bank holds, garnishes the rest from later gains, turns overdue, outlaws
/// with a warrant, and a pardon returns everything taken.
/// </summary>
[TestOf(typeof(WGBenchSystem))]
public sealed class WGBenchTest : InteractionTest
{
    private const string Judge = "WGBenchTestJudge";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGBenchTestJudge
  name: bench test judge
  components:
  - type: Hands
  - type: MindContainer
";

    [Test]
    public async Task TicketGarnishPardonTest()
    {
        var bench = SEntMan.System<WGBenchSystem>();
        var bank = SEntMan.System<BankSystem>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var user = ServerSession.UserId;

        // The offender's character holds 20,000 and carries their bank account.
        var save = Task.CompletedTask;
        await Server.WaitPost(() =>
        {
            var p = prefs.GetPreferences(user);
            var profile = (HumanoidCharacterProfile) p.SelectedCharacter;
            save = prefs.SetProfile(user, p.SelectedCharacterIndex, profile.WithBankBalance(20_000));
            SEntMan.EnsureComponent<BankAccountComponent>(SPlayer);
        });
        await PoolManager.WaitUntil(Server, () => save.IsCompleted, maxTicks: 300);

        EntityUid judge = default;
        await Server.WaitPost(() => judge = SEntMan.SpawnAttachedTo(Judge, SEntMan.GetCoordinates(PlayerCoords)));

        int Balance()
        {
            bank.TryGetBalance(ServerSession, out var balance);
            return balance;
        }

        List<WGBenchChargeRequest> Charges(params (string Law, int Fine)[] laws)
        {
            return laws.Select(l => new WGBenchChargeRequest { Law = l.Law, Fine = l.Fine }).ToList();
        }

        // 10,000 + 15,000 against 20,000: all of it is taken, 5,000 is owed, and the judge gets the stamped ticket.
        WGBenchTicket? first = null;
        await Server.WaitAssertion(() =>
        {
            Assert.That(bench.IsJudge(judge), Is.False, "A mob with no judge's job is not on the Bench.");
            var error = bench.Issue(judge, SPlayer, Charges(("WGLawTrespass", 10_000), ("WGLawFalseDistress", 15_000)),
                "Test Hull", "test notes", out first);
            Assert.That(error, Is.Null);
            Assert.That(first, Is.Not.Null);
            Assert.That(first!.Total, Is.EqualTo(25_000));
            Assert.That(first.Paid, Is.EqualTo(20_000));
            Assert.That(first.Owed, Is.EqualTo(5_000));
            Assert.That(first.Status, Is.EqualTo(WGBenchTicketStatus.Owing));
            Assert.That(Balance(), Is.EqualTo(0));

            var papers = SEntMan.EntityQuery<PaperComponent>().ToList();
            Assert.That(papers.Any(p => p.Content.Contains("Ticket #") && p.StampedBy.Count > 0),
                $"No stamped ticket was handed over. Papers: {string.Join(" | ", papers.Select(p => $"{p.StampedBy.Count} stamps: {p.Content}"))}");
        });

        // A law ticked twice counts once, and a huge custom charge is held to the custom limit.
        await Server.WaitAssertion(() =>
        {
            var requests = Charges(("WGLawBrandishing", 5_000), ("WGLawBrandishing", 5_000));
            requests.Add(new WGBenchChargeRequest { Title = "Being annoying", Fine = 20_000_000 });
            Assert.That(bench.Issue(judge, SPlayer, requests, "", "", out var capped), Is.Null);
            Assert.That(capped!.Charges, Has.Count.EqualTo(2));
            Assert.That(capped.Uncapped, Is.EqualTo(5_000 + WGBenchMath.MaxCustomFine));
            Assert.That(bench.Pardon(capped.Number, "test"), Is.True);
        });

        // A fine outside the law's range is clamped to it.
        await Server.WaitAssertion(() =>
        {
            Assert.That(bench.Issue(judge, SPlayer, Charges(("WGLawBrandishing", 999_999)), "", "", out var clamped), Is.Null);
            Assert.That(clamped!.Total, Is.EqualTo(10_000));
            Assert.That(bench.Pardon(clamped.Number, "test"), Is.True);
        });

        // A 4,000 gain has half taken for the debt on the next update.
        await Server.WaitAssertion(() => Assert.That(bank.TryBankDeposit(SPlayer, 4_000, tax: false), Is.True));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(first!.Owed, Is.EqualTo(3_000));
            Assert.That(first.Paid, Is.EqualTo(22_000));
            Assert.That(Balance(), Is.EqualTo(2_000));
            Assert.That(bench.Owed(user), Is.EqualTo(3_000));
        });

        // A pardon returns everything taken and drops the debt.
        await Server.WaitAssertion(() =>
        {
            Assert.That(bench.Pardon(first!.Number, "test"), Is.True);
            Assert.That(bench.Pardon(first.Number, "test"), Is.False, "A ticket is pardoned once.");
            Assert.That(first.Status, Is.EqualTo(WGBenchTicketStatus.Pardoned));
            Assert.That(bench.Owed(user), Is.EqualTo(0));
            Assert.That(Balance(), Is.EqualTo(24_000));
        });

        // An offender pays what is left early, from the bank and then from the thalers in hand.
        await Server.WaitAssertion(() =>
        {
            Assert.That(bench.Issue(judge, SPlayer, Charges(("WGLawDeepTrespass", 60_000)), "", "", out var owing), Is.Null);
            Assert.That(owing!.Owed, Is.EqualTo(36_000));
            Assert.That(bench.PayDebt(SPlayer, out var none), Is.EqualTo(36_000));
            Assert.That(none, Is.Zero, "An empty bank and empty hands paid something.");

            var cash = SEntMan.SpawnAttachedTo("SpaceCash", SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.System<Content.Server.Stack.StackSystem>().SetCount(cash, 40_000);
            Assert.That(SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(SPlayer, cash, checkActionBlocker: false), Is.True);
            Assert.That(bench.PayDebt(SPlayer, out var paid), Is.Zero);
            Assert.That(paid, Is.EqualTo(36_000));
            Assert.That(SEntMan.GetComponent<Content.Shared.Stacks.StackComponent>(cash).Count, Is.EqualTo(4_000), "It took more than was owed.");
            Assert.That(owing.Status, Is.EqualTo(WGBenchTicketStatus.Paid));
            Assert.That(bench.Pardon(owing.Number, "test"), Is.True);
            Assert.That(bank.TryBankWithdraw(SPlayer, 36_000), Is.True);
            SEntMan.DeleteEntity(cash);
        });

        // With no deadline, a ticket the bank can't cover turns overdue on the next update.
        WGBenchTicket? late = null;
        await Server.WaitAssertion(() =>
        {
            cfg.SetCVar(BenchCVars.DeadlineMinutes, 0);
            Assert.That(bench.Issue(judge, SPlayer, Charges(("WGLawDeepTrespass", 60_000)), "", "", out late), Is.Null);
            Assert.That(late!.Owed, Is.EqualTo(36_000));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(late!.Status, Is.EqualTo(WGBenchTicketStatus.Overdue));
            Assert.That(bench.Pardon(late.Number, "test"), Is.True);
            cfg.SetCVar(BenchCVars.DeadlineMinutes, BenchCVars.DeadlineMinutes.DefaultValue);
        });

        // Outlawry takes no fine and puts a warrant on the offender; a pardon lifts it.
        await Server.WaitAssertion(() =>
        {
            var before = Balance();
            Assert.That(bench.Issue(judge, SPlayer, Charges(("WGLawSedition", 50_000)), "", "", out var outlaw), Is.Null);
            Assert.That(outlaw!.Total, Is.EqualTo(0));
            Assert.That(outlaw.Status, Is.EqualTo(WGBenchTicketStatus.Outlawed));
            Assert.That(Balance(), Is.EqualTo(before));
            Assert.That(SEntMan.HasComponent<WGShipbreakerWarrantComponent>(SPlayer));
            Assert.That(bench.Pardon(outlaw.Number, "test"), Is.True);
        });
        await RunTicks(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<WGShipbreakerWarrantComponent>(SPlayer), Is.False));

        // A judge can't ticket themselves, and an unknown law is no charge.
        await Server.WaitAssertion(() =>
        {
            Assert.That(bench.Issue(SPlayer, SPlayer, Charges(("WGLawTrespass", 10_000)), "", "", out _), Is.Not.Null);
            Assert.That(bench.Issue(judge, SPlayer, Charges(("WGLawNoSuchLaw", 10_000)), "", "", out _), Is.Not.Null);
        });
    }

    /// <summary>
    /// Money paid to any of a debtor's characters is garnished from the selected one, and switching to a richer
    /// character is no gain.
    /// </summary>
    [Test]
    public async Task GarnishCountsEveryCharacterTest()
    {
        var bench = SEntMan.System<WGBenchSystem>();
        var bank = SEntMan.System<BankSystem>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = Client.ResolveDependency<IClientPreferencesManager>();
        var user = ServerSession.UserId;
        HumanoidCharacterProfile Character(int slot) => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        var selected = prefs.GetPreferences(user).SelectedCharacterIndex;
        var other = prefs.GetPreferences(user).Characters.Keys.Max() + 1;
        var original = Character(selected);

        async Task Save(int slot, HumanoidCharacterProfile profile)
        {
            var save = Task.CompletedTask;
            await Server.WaitPost(() => save = prefs.SetProfile(user, slot, profile));
            await PoolManager.WaitUntil(Server, () => save.IsCompleted, maxTicks: 300);
            await save;
        }

        async Task PayOther(int amount)
        {
            await Server.WaitAssertion(() =>
                Assert.That(bank.TryBankDeposit(ServerSession, prefs.GetPreferences(user), Character(other), amount, out _), Is.True));
            await RunSeconds(3);
        }

        async Task Select(int slot)
        {
            await Client.WaitPost(() => clientPrefs.SelectCharacter(slot));
            await PoolManager.WaitUntil(Server, () => prefs.GetPreferences(user).SelectedCharacterIndex == slot, maxTicks: 300);
        }

        await Save(selected, original.WithBankBalance(20_000));
        await Save(other, original.WithName("Alex Morgan").WithBankBalance(500_000));

        WGBenchTicket? ticket = null;
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<BankAccountComponent>(SPlayer);
            var judge = SEntMan.SpawnAttachedTo(Judge, SEntMan.GetCoordinates(PlayerCoords));
            var charges = new List<WGBenchChargeRequest>
            {
                new() { Law = "WGLawTrespass", Fine = 10_000 },
                new() { Law = "WGLawFalseDistress", Fine = 15_000 },
            };
            Assert.That(bench.Issue(judge, SPlayer, charges, "", "", out ticket), Is.Null);
            Assert.That(ticket!.Owed, Is.EqualTo(5_000));
            Assert.That(Character(selected).BankBalance, Is.Zero);
        });

        // The selected account is empty, so the cut can't be taken.
        await PayOther(1_000);
        Assert.That(ticket!.Owed, Is.EqualTo(5_000));
        Assert.That(Character(other).BankBalance, Is.EqualTo(501_000));

        // Half of what the other character is paid comes out of the selected account.
        await Save(selected, Character(selected).WithBankBalance(10_000));
        await PayOther(4_000);
        Assert.That(ticket.Owed, Is.EqualTo(3_000));
        Assert.That(Character(selected).BankBalance, Is.EqualTo(8_000));
        Assert.That(Character(other).BankBalance, Is.EqualTo(505_000));

        // Playing the richer character, only the 2,000 paid to it counts.
        await Server.WaitPost(() => prefs.ResendPreferences(user));
        await RunTicks(5);
        await Select(other);
        await Server.WaitAssertion(() => Assert.That(bank.TryBankDeposit(SPlayer, 2_000, tax: false), Is.True));
        await RunSeconds(3);
        Assert.That(ticket.Owed, Is.EqualTo(2_000));
        Assert.That(Character(other).BankBalance, Is.EqualTo(506_000));
        Assert.That(Character(selected).BankBalance, Is.EqualTo(8_000));

        await Server.WaitAssertion(() => Assert.That(bench.Pardon(ticket.Number, "test"), Is.True));
        await Select(selected);
        await Client.WaitPost(() => clientPrefs.DeleteCharacter(other));
        await PoolManager.WaitUntil(Server, () => !prefs.GetPreferences(user).Characters.ContainsKey(other), maxTicks: 300);
        await Save(selected, original);
    }

    /// <summary>A judge's disabler harpoon starts loaded and draws a fresh dart after its interval once emptied.</summary>
    [Test]
    public async Task HarpoonRearmsTest()
    {
        EntityUid gun = default;
        await Server.WaitPost(() =>
        {
            gun = SEntMan.Spawn("WGBenchHarpoonGun", MapCoordinates.Nullspace);
            SEntMan.GetComponent<WGBenchHarpoonComponent>(gun).Interval = System.TimeSpan.FromSeconds(1);
        });
        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            var ammo = SEntMan.GetComponent<BallisticAmmoProviderComponent>(gun);
            Assert.That(ammo.Count, Is.EqualTo(1), "The harpoon should start loaded.");
            SEntMan.System<Content.Server.Weapons.Ranged.Systems.GunSystem>().SetBallisticUnspawned((gun, ammo), 0);
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<BallisticAmmoProviderComponent>(gun).Count, Is.EqualTo(1), "No dart was drawn."));
        await Server.WaitPost(() => SEntMan.DeleteEntity(gun));
    }
}
