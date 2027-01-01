#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.ShipCommand;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Ranks, gains, perks, first look, ledger, drift, prices, runs, favours and mentors.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractStandingTest
{
    private const string Run = "WGTestStandingRun";
    private const string Chain = "WGTestStandingChain";
    private const string Contractor = "WGContractorSevastopol";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgContract
  id: {Run}
  contractor: {Contractor}
  category: Delivery
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  deposit: 500
  minutes: 40
  weight: 0
  objective: !type:WGContractCourier
    package: WGContractParcel
    from: Board
    to: Contractor

- type: wgContract
  id: {Chain}
  contractor: {Contractor}
  category: Delivery
  tier: 3
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 40
  weight: 0
  objective: !type:WGContractCourier
    package: WGContractParcel
    from: Board
    to: Contractor
";

    [Test]
    public async Task RanksAndGainsFollowTheTable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var table = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding");
            Assert.Multiple(() =>
            {
                Assert.That(table.Ranks[0].Tier, Is.Zero, "The lowest rank should open no work.");
                Assert.That(table.Ranks.Max(r => r.Tier), Is.EqualTo(table.Gain.Count), "Some tier is open to no rank.");
                Assert.That(table.Gain, Is.Ordered, "A higher tier should never earn less.");
                Assert.That(table.Ranks[1].From, Is.GreaterThan(table.Min));
                Assert.That(table.Ranks[^1].From, Is.LessThan(table.Max), "The top rank cannot be reached.");
                for (var i = 0; i < table.Ranks.Count; i++)
                {
                    var rank = table.Ranks[i];
                    Assert.That(loc.HasString(rank.Name), Is.True, $"{rank.Name} has no string.");
                    if (i == 0)
                        continue;

                    var below = table.Ranks[i - 1];
                    Assert.That(rank.From, Is.GreaterThan(below.From), $"{rank.Name} holds from no higher than the rank below it.");
                    Assert.That(rank.Tier >= below.Tier && rank.Pay >= below.Pay && (rank.NoDeposit || !below.NoDeposit)
                                && (rank.FirstLook || !below.FirstLook), Is.True, $"{rank.Name} gives less than the rank below it.");
                }

                Assert.That(contracts.RankName(contracts.RankOf(-501)), Is.EqualTo("wg-contract-rank-hostile"));
                Assert.That(contracts.RankName(contracts.RankOf(-1)), Is.EqualTo("wg-contract-rank-distrusted"));
                Assert.That(contracts.RankName(contracts.RankOf(0)), Is.EqualTo("wg-contract-rank-applicant"), "A newcomer should be an applicant.");
                Assert.That(contracts.RankName(contracts.RankOf(250)), Is.EqualTo("wg-contract-rank-junior"));
                Assert.That(contracts.RankForTier(1), Is.EqualTo(contracts.RankOf(-1)), "Tier 1 should be open to the distrusted.");
                Assert.That(contracts.RankForTier(2), Is.EqualTo(contracts.RankOf(0)), "Tier 2 should be open to newcomers.");

                var applicant = contracts.RankOf(0);
                var contractor = contracts.RankOf(750);
                Assert.That(contracts.Gain(3, applicant, 0, out var beneath), Is.EqualTo(200));
                Assert.That(beneath, Is.False);
                Assert.That(contracts.Gain(3, applicant, 2, out _), Is.EqualTo(240), "Each bonus met should add a tenth.");
                Assert.That(contracts.Gain(2, contractor, 0, out beneath), Is.EqualTo(25), "Work two tiers beneath a rank should earn a quarter.");
                Assert.That(beneath, Is.True);
                Assert.That(contracts.Gain(3, contractor, 0, out beneath), Is.EqualTo(200), "One tier down is not beneath a rank.");
                Assert.That(beneath, Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RanksGivePayDepositsAndFirstLook()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var name = server.ResolveDependency<ILocalizationManager>().GetString("wg-contractor-sevastopol");

        EntityUid central = default, sevastopol = default, board = default, mob = default;
        WGContractHolder holder = default;
        WGContract run = default!;
        var owedBefore = 0;
        await server.WaitAssertion(() =>
        {
            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Standing");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;

            // An applicant pays the deposit, and this one has no account to pay it from.
            run = contracts.PostOffer(Run)!;
            Assert.That(run.Deposit, Is.EqualTo(500));
            var view = contracts.State(mob).Offers.Single(o => o.Id == run.Id);
            Assert.That(view.Deposit, Is.EqualTo(500));
            Assert.That(view.Perk, Is.Null, "An applicant's rank was shown adding to an offer.");
            Assert.That(contracts.TryAccept(mob, run.Id, board), Is.Not.Null, "An applicant took a job without its deposit.");

            // A Contractor has deposits waived and is paid more.
            contracts.GrantStanding(holder, Contractor, 800);
            view = contracts.State(mob).Offers.Single(o => o.Id == run.Id);
            Assert.That(view.Deposit, Is.Zero, "A waived deposit was still shown.");
            Assert.That(view.Perk, Is.Not.Null, "The offer did not say what the rank adds.");
            Assert.That(contracts.TryAccept(mob, run.Id, board), Is.Null, "A rank that waives deposits still needed one.");
            Assert.That(run.Deposit, Is.Zero);
            owedBefore = contracts.Owed(holder);
            foreach (var parcel in run.Items)
            {
                entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
                xforms.SetCoordinates(parcel, new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 1.5f, 1.5f));
            }
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed), "Delivered parcels did not complete the run.");
            var memberPay = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").Ranks.Single(r => r.From == 750).Pay;
            Assert.That(contracts.Owed(holder) - owedBefore, Is.EqualTo(run.Reward + (int) MathF.Round(run.Reward * memberPay)),
                "A Member was not paid their rank's rate.");

            // Tier 1 is well beneath what a Contractor may take, so it earns a quarter.
            var gain = contracts.Gain(1, contracts.RankOf(800), 0, out var beneath);
            Assert.That(beneath, Is.True);
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(800 + gain));
            var card = contracts.State(mob).Standing.Single(s => s.Contractor == name);
            Assert.That(card.Ledger.Select(c => c.Points), Is.EqualTo(new[] { gain, 800 }), "The card did not list the changes, newest first.");
            Assert.That(card.Ledger[0].Reason, Does.Contain("beneath your rank"));
            Assert.That(card.Rank, Is.EqualTo("Contractor"));
            Assert.That(card.RankFrom, Is.EqualTo(750));
            Assert.That(card.NextRankAt, Is.EqualTo(1750));
            Assert.That(card.Perks, Does.Contain("No deposits"));
            Assert.That(card.Next, Does.Contain("Experienced Contractor"), "The card did not say what the next rank adds.");
        });

        // A refilled offer is shown first to the senior ranks; the card keeps only the latest changes.
        await server.WaitAssertion(() =>
        {
            var offer = contracts.PostOffer(Run)!;
            offer.FirstLookUntil = timing.CurTime + TimeSpan.FromMinutes(2);
            Assert.That(contracts.Locked(holder, offer), Does.Contain("Senior Contractor"), "A Contractor saw new work before the senior ranks.");
            contracts.GrantStanding(holder, Contractor, 3500);
            Assert.That(contracts.Locked(holder, offer), Is.Null, "A Senior Contractor did not get the first look.");

            for (var i = 0; i < 6; i++)
            {
                contracts.GrantStanding(holder, Contractor, 1, "test");
            }

            Assert.That(contracts.State(mob).Standing.Single(s => s.Contractor == name).Ledger, Has.Count.EqualTo(5));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Read as the character comes into a shift, bad standing mends toward neutral and good standing is kept.</summary>
    [Test]
    public async Task BadStandingMends()
    {
        // Dirty: the test puts a body on a test map.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var db = server.ResolveDependency<Content.Server.Database.IServerDbManager>();
        var contracts = server.System<WGContractSystem>();
        var user = pair.Player!.UserId;
        var name = $"Mending Contractor {Guid.NewGuid().ToString()[..6]}";
        await db.SetContractStandingAsync(user.UserId, name, "WGContractorMMC", -300, -1, 0, 0);
        await db.SetContractStandingAsync(user.UserId, name, Contractor, 900, -1, 2, 900);
        var holder = new WGContractHolder(user, name);

        await server.WaitPost(() =>
        {
            var minds = server.System<SharedMindSystem>();
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            minds.TransferTo(minds.CreateMind(user, name).Owner, mob);
        });
        for (var i = 0; i < 60 && contracts.Standing(holder, Contractor) == 0; i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(900), "Good standing faded between shifts.");
            Assert.That(contracts.Standing(holder, "WGContractorMMC"), Is.EqualTo(-200), "Bad standing did not mend between shifts.");
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(2), "Stored favours were not read back.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Rank discounts, distrust surcharges, refusal except at Central, and no ship discounts.</summary>
    [Test]
    public async Task PricesFollowStanding()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var services = entMan.System<WGShipServiceSystem>();

        await server.WaitAssertion(() =>
        {
            var sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            var grid = ContractFlowTest.Largest(server, sevastopol);
            var vendor = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(grid, 4.5f, 4.5f));
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            // A name of its own: standing granted here is stored, and the pooled player's other shoppers would read it back.
            var mind = minds.CreateMind(pair.Player!.UserId, $"Test Shopper {Guid.NewGuid().ToString()[..6]}");
            minds.TransferTo(mind.Owner, mob);
            var holder = contracts.HolderOf(mob)!.Value;
            // No random sale day or short-handed station here to move the prices tested.
            contracts.SetSaleDay("WGContractorAnomalousLab");
            contracts.SetShortHanded("WGContractorAnomalousLab");

            var memberRate = 1000 - (int) Math.Round(1000 * server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding")
                .Ranks.Single(r => r.From == 750).Discount);
            Assert.Multiple(() =>
            {
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000, out var rule), Is.EqualTo(1000), "A newcomer was charged other than the list price.");
                Assert.That(rule, Is.Null);

                contracts.GrantStanding(holder, Contractor, 800);
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000, out rule), Is.EqualTo(memberRate), "A Contractor was not given their rank's rate at home.");
                Assert.That(rule, Does.Contain("Contractor rate"));
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Counter, 1000), Is.EqualTo(memberRate));
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Shipyard, 1000), Is.EqualTo(1000), "A ship was discounted.");
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Drydock, 1000), Is.EqualTo(1000), "Drydock work was discounted with no standing with its trade.");

                // The MMC's trade is drydock work, discounted wherever it is sold.
                contracts.GrantStanding(holder, "WGContractorMMC", 800);
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Drydock, 1000), Is.EqualTo(memberRate), "The MMC's ranks were not given its trade discount away from home.");

                contracts.GrantStanding(holder, Contractor, -1100);
                Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000, out rule), Is.EqualTo(1100), "The distrusted did not pay more at home.");
                Assert.That(rule, Does.Contain("Distrusted"));
                Assert.That(services.Refuses(vendor, mob, WGShipServiceKind.Vending, out _), Is.False);

                contracts.GrantStanding(holder, Contractor, -300);
                Assert.That(services.Refuses(vendor, mob, WGShipServiceKind.Vending, out var reason), Is.True, "The hostile were served at home.");
                Assert.That(reason, Does.Contain("won't serve you"));
                Assert.That(services.Refuses(vendor, mob, out _), Is.False, "A check with no kind of service refused someone.");

                // Central never turns anyone away: its Hostile pay a quarter more instead.
                var central = ContractFlowTest.Station(server, map, new Vector2(-4000f, 0f), "Frontier");
                var plaza = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
                contracts.GrantStanding(holder, "WGContractorCaelPort", -600);
                Assert.That(services.Refuses(plaza, mob, WGShipServiceKind.Vending, out _), Is.False, "Central turned the Hostile away.");
                Assert.That(services.Quote(plaza, mob, WGShipServiceKind.Vending, 1000), Is.EqualTo(1250), "Central's Hostile did not pay a quarter more.");

                // Off any station only trade discounts apply.
                var loose = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
                entMan.System<SharedMapSystem>().SetTile(loose.Owner, loose.Comp, Robust.Shared.Maths.Vector2i.Zero, map.Tile.Tile);
                var stall = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(loose.Owner, 0.5f, 0.5f));
                Assert.That(services.Quote(stall, mob, WGShipServiceKind.Vending, 1000), Is.EqualTo(1000));
                Assert.That(services.Quote(stall, mob, WGShipServiceKind.Drydock, 1000), Is.EqualTo(memberRate));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Runs, favours (earned, spent, forgotten) and mentoring.</summary>
    [Test]
    public async Task StreaksFavoursAndMentors()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var name = server.ResolveDependency<ILocalizationManager>().GetString("wg-contractor-sevastopol");

        EntityUid sevastopol = default, board = default, mob = default;
        WGContractHolder holder = default;
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Regular");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
            _ = contracts.LoadStanding(holder);
        });
        await pair.RunTicksSync(10);

        // Four runs in a row: +0%, +10%, +20%, +30% standing, the last at the regular's rate.
        var gains = new[] { 50, 55, 60, 65 };
        for (var i = 0; i < gains.Length; i++)
        {
            WGContract run = default!;
            var before = 0;
            var owed = 0;
            await server.WaitAssertion(() =>
            {
                run = contracts.PostOffer(Run)!;
                before = contracts.Standing(holder, Contractor);
                owed = contracts.Owed(holder);
                if (i == 3)
                    Assert.That(contracts.State(mob).Offers.Single(o => o.Id == run.Id).Perk, Does.Contain("Regular's rate"), "The offer did not show the regular's rate.");
                Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
                foreach (var parcel in run.Items)
                {
                    entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
                    xforms.SetCoordinates(parcel, new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 1.5f, 1.5f));
                }
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
                Assert.That(contracts.Standing(holder, Contractor) - before, Is.EqualTo(gains[i]), $"Run {i + 1} in a row earned the wrong standing.");
                // The first is a newcomer's first contract this shift, paid more; the fourth is at the regular's rate.
                var table = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding");
                var expected = i switch
                {
                    0 => run.Reward + (int) MathF.Round(run.Reward * table.NewcomerPay),
                    3 => run.Reward + (int) MathF.Round(run.Reward * table.RegularPay),
                    _ => run.Reward,
                };
                Assert.That(contracts.Owed(holder) - owed, Is.EqualTo(expected), $"Run {i + 1} in a row was paid the wrong rate.");
            });
        }

        // A newcomer must also be under the newbie playtime, set to zero here.
        await server.WaitAssertion(() =>
        {
            var hours = server.CfgMan.GetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours);
            Assert.That(contracts.IsNewcomer(holder, Contractor), Is.True, "A new player's Applicant was not a newcomer.");
            server.CfgMan.SetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours, 0f);
            Assert.That(contracts.IsNewcomer(holder, Contractor), Is.False, "A player past the newbie playtime counted as a newcomer.");
            server.CfgMan.SetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours, hours);
        });

        await server.WaitAssertion(() =>
        {
            var card = contracts.State(mob).Standing.Single(s => s.Contractor == name);
            Assert.That(card.Streak, Does.Contain("4 in a row").And.Contain("regular"), "The card did not show the run.");
            Assert.That(card.Ledger[0].Reason, Does.Contain("4 in a row"));

            // Abandoning one ends the run.
            var dropped = contracts.PostOffer(Run)!;
            Assert.That(contracts.ForceAccept(mob, dropped.Id, board), Is.True);
            Assert.That(contracts.TryAbandon(holder, dropped.Id), Is.True);
            Assert.That(contracts.Streak(holder, Contractor), Is.Zero, "Abandoning a job did not end the run.");
            Assert.That(contracts.State(mob).Standing.Single(s => s.Contractor == name).Streak, Is.Null);

            // The fourth job in the run left a favour owed; cleared, so the ranks below count from none.
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1), "Four jobs in a row did not leave a favour owed.");
            Assert.That(contracts.AdminSetFavours(holder, Contractor, 0, "test"), Is.Null);

            // 230 less 100 is 130; 700 more reaches Junior and Contractor for the first time.
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(130));
            Assert.That(contracts.Favours(holder, Contractor), Is.Zero);
            contracts.GrantStanding(holder, Contractor, 700);
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(2), "Reaching two ranks did not earn two favours.");

            // Holding an offer keeps it from everyone else.
            var held = contracts.PostOffer(Run)!;
            Assert.That(contracts.TryFavour(mob, WGContractFavour.Hold, held.Id), Is.Null);
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1));
            var other = new WGContractHolder(new NetUserId(Guid.NewGuid()), "Someone Else");
            Assert.That(contracts.Locked(other, held), Does.Contain("favour holds"), "A held offer was open to someone else.");
            Assert.That(contracts.Locked(holder, held), Is.Null, "A held offer was closed to the one it was held for.");

            // A chain's next step is kept for the crew that began it, whatever their rank.
            var step = contracts.PostOffer(Chain)!;
            Assert.That(contracts.Locked(other, step), Does.Contain("Junior Contractor"), "A tier 3 offer was open to an Applicant.");
            step.ReservedFor = other.User;
            step.FollowUp = true;
            Assert.That(contracts.Locked(other, step), Is.Null, "A chain's next step was closed to the crew that began it by rank.");
            contracts.Withdraw(step.Id);
            Assert.That(contracts.State(mob).Offers.Single(o => o.Id == held.Id).HeldUntil, Is.Not.Null);

            // More time, once per contract; then being let off loses no standing.
            Assert.That(contracts.ForceAccept(mob, held.Id, board), Is.True);
            var deadline = held.Deadline;
            Assert.That(contracts.TryFavour(mob, WGContractFavour.Extend, held.Id), Is.Null);
            Assert.That(held.Deadline - deadline, Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(contracts.TryFavour(mob, WGContractFavour.Extend, held.Id), Is.Not.Null, "A spent-out holder bought more time.");
            contracts.GrantStanding(holder, Contractor, 1000);
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1), "Reaching Experienced did not earn a favour.");
            Assert.That(contracts.TryFavour(mob, WGContractFavour.Extend, held.Id), Does.Contain("already"), "A contract was given more time twice.");
            var standing = contracts.Standing(holder, Contractor);
            Assert.That(contracts.TryFavour(mob, WGContractFavour.LetOff, held.Id), Is.Null);
            Assert.That(held.Status, Is.EqualTo(WGContractStatus.Void));
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(standing), "Being let off cost standing.");
            Assert.That(contracts.Favours(holder, Contractor), Is.Zero);

            // Senior and Partner at once, then a word with the MMC.
            contracts.GrantStanding(holder, Contractor, 5000);
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(2));
            Assert.That(contracts.TryFavour(mob, WGContractFavour.Word, 0, Contractor, "WGContractorMMC"), Is.Null);
            Assert.That(contracts.Standing(holder, "WGContractorMMC"),
                Is.EqualTo(server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").WordStanding));
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1));
            Assert.That(contracts.Favours(holder, "WGContractorMMC"), Is.Zero, "A rank reached by a word earned a favour to pass on.");

            // Five ranks at once still earn no more than three.
            contracts.GrantStanding(holder, "WGContractorMMC", 6000);
            Assert.That(contracts.Favours(holder, "WGContractorMMC"), Is.EqualTo(3), "Favours went past the most a contractor gives.");

            // A contractor never speaks to its rival, and forgets its favours once standing falls below neutral.
            var harm = server.ProtoMan.EnumeratePrototypes<WGContractPrototype>()
                .First(p => p.Harms.Count > 0 && p.Contractor.Id != Contractor && p.Contractor.Id != "WGContractorMMC");
            var giver = harm.Contractor.Id;
            var rival = harm.Harms.Keys.First().Id;
            contracts.GrantStanding(holder, giver, 300);
            Assert.That(contracts.Favours(holder, giver), Is.EqualTo(1));
            Assert.That(contracts.TryFavour(mob, WGContractFavour.Word, 0, giver, rival), Does.Contain("won't put in a word"));
            Assert.That(contracts.Favours(holder, giver), Is.EqualTo(1), "A refused word still cost a favour.");
            contracts.GrantStanding(holder, giver, -400);
            Assert.That(contracts.Favours(holder, giver), Is.Zero, "Favours survived standing falling below neutral.");
            contracts.GrantStanding(holder, giver, 400);
            Assert.That(contracts.Favours(holder, giver), Is.Zero, "A rank reached again earned a second favour.");

            // A swap either posts other work in its place or keeps the offer and the favour.
            var swapped = contracts.PostOffer(Run)!;
            var error = contracts.TryFavour(mob, WGContractFavour.Reroll, swapped.Id);
            if (error == null)
            {
                Assert.That(contracts.Get(swapped.Id), Is.Null, "A swapped offer stayed on the board.");
                Assert.That(contracts.Favours(holder, Contractor), Is.Zero);
            }
            else
            {
                Assert.That(contracts.Get(swapped.Id), Is.Not.Null, "A failed swap lost the offer.");
                Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1), "A failed swap cost a favour.");
            }

            // A Partner mentors another player's newcomer, never themselves; a newcomer mentors no one.
            var newcomer = new WGContractHolder(new NetUserId(Guid.NewGuid()), "New Hand");
            Assert.That(contracts.Mentee(holder, Contractor, new[] { newcomer }), Is.EqualTo(newcomer));
            Assert.That(contracts.Mentee(holder, Contractor, new[] { holder }), Is.Null);
            Assert.That(contracts.Mentee(newcomer, Contractor, new[] { holder }), Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Senior is paid a retainer as their standing loads each shift, and an Experienced rank's pallet sales at the station pay a premium.</summary>
    [Test]
    public async Task RetainersAndBuyBacks()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var db = server.ResolveDependency<Content.Server.Database.IServerDbManager>();
        // The player's own, so the character can be put in the round: a retainer is paid to no one who isn't.
        var user = pair.Player!.UserId.UserId;
        var retainedName = $"Retained Contractor {Guid.NewGuid().ToString()[..6]}";
        await db.SetContractStandingAsync(user, retainedName, Contractor, 4000, -1, 0, 4000);
        var retained = new WGContractHolder(new NetUserId(user), retainedName);
        var senior = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").Ranks.Last(r => r.From <= 4000);
        var experienced = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").Ranks.Last(r => r.From <= 1750);
        await server.WaitPost(() =>
        {
            // In the round, as the retainer is paid only to a character who is.
            var body = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(retained.User, retained.Character).Owner, body);
            _ = contracts.LoadStanding(retained);
        });
        for (var i = 0; i < 60 && contracts.Owed(retained) == 0; i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.Owed(retained), Is.EqualTo(senior.Retainer), "A Senior was not paid their retainer.");

            var station = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            var grid = ContractFlowTest.Largest(server, station);
            var console = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(grid, 4.5f, 4.5f));
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Seller");
            minds.TransferTo(mind.Owner, mob);
            var seller = contracts.HolderOf(mob)!.Value;
            var good = entMan.SpawnAttachedTo("SheetSteel", new EntityCoordinates(grid, 1.5f, 1.5f));
            var price = entMan.System<Content.Server.Cargo.Systems.PricingSystem>().GetPrice(good, includeContents: false);
            Assert.That(price, Is.GreaterThan(0));

            var sale = new Content.Server._WG.CargoSales.WGPalletSaleEvent(new HashSet<EntityUid> { good }, grid, console, mob);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sale);
            Assert.That(contracts.Owed(seller), Is.Zero, "A newcomer was paid a buy-back.");

            contracts.GrantStanding(seller, Contractor, 1750);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sale);
            Assert.That(contracts.Owed(seller), Is.EqualTo((int) Math.Round(price * experienced.BuyBack)), "An Experienced rank's sale paid no buy-back.");
        });

        await pair.CleanReturnAsync();
    }
}
