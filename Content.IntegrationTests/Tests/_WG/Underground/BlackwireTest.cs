#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.Server._NF.Bank;
using Content.Server._Mono.MonoCoins;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared.Verbs;
using Content.Server._WG.Bench;
using Content.Server._WG.Contracts;
using Content.Server._WG.Traders;
using Content.Server._WG.Underground;
using Content.Server._WG.WolfChem.Narcotics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Preferences.Managers;
using Content.Server.Stack;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Traders;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>Issued PDAs, character reserves and the two competing outcomes of a Blackwire theft.</summary>
[TestFixture]
public sealed class BlackwireTest
{
    [TestCase(int.MinValue, 0)]
    [TestCase(100_000, 0)]
    [TestCase(100_004, 0)]
    [TestCase(100_005, 1)]
    [TestCase(250_000, 30_000)]
    [TestCase(500_000, 80_000)]
    [TestCase(1_000_000, 180_000)]
    [TestCase(2_600_000, 500_000)]
    [TestCase(7_599_999, 1_499_999)]
    [TestCase(7_600_000, 1_500_000)]
    [TestCase(10_000_000, 1_980_000)]
    [TestCase(10_100_000, 2_000_000)]
    [TestCase(int.MaxValue, 2_000_000)]
    public void ProtectedBalanceAndCap(int balance, int exposed)
    {
        Assert.That(WGContractSystem.Skimmable(balance), Is.EqualTo(exposed));
    }

    [TestCase(50_000, 50_004, 0, 0)]
    [TestCase(50_000, 50_005, 0, 1)]
    [TestCase(100_000, 1_000_000, 0, 200_000)]
    [TestCase(100_005, 10_000_000, 5, 1_999_995)]
    [TestCase(150_000, 10_000_000, 50_000, 1_950_000)]
    [TestCase(900_000, 100_000, 180_000, 0)]
    [TestCase(150_000, long.MaxValue, 50_000, 1_950_000)]
    public void ProtectOnceAcrossBothBalances(int checking, long savings, int bankPart, int savingsPart)
    {
        Assert.That(WGContractSystem.SplitHold(checking, savings),
            Is.EqualTo(new WGContractSystem.WireHold(bankPart, savingsPart)));
    }

    [TestCase(1_000_000, 0, 180_000, 0)]
    [TestCase(1, 1_000_000, 0, 180_000)]
    [TestCase(150_000, 10_000_000, 50_000, 1_950_000)]
    [TestCase(100_005, 10_000_000, 5, 1_999_995)]
    public async Task CashOutAndRecovery(int checking, int savings, int bankPart, int savingsPart)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var rate = server.ResolveDependency<IGameTiming>().TickRate;
        var sessions = (await server.AddDummySessions(7)).ToArray();
        await PoolManager.WaitUntil(server, () => sessions.All(s => prefs.HavePreferencesLoaded(s)));
        var contracts = em.System<WGContractSystem>();
        var bench = em.System<WGBenchSystem>();
        var hands = em.System<SharedHandsSystem>();
        var bank = em.System<BankSystem>();
        var coins = server.ResolveDependency<MonoCoinsManager>();
        var bodies = new EntityUid[sessions.Length];
        var slots = new int[sessions.Length];
        EntityUid central = default, grail = default, board = default, rook = default, thief = default;
        EntityUid token = default, pda = default, tool = default;
        WGContract job = default!;
        int StartingBalance(int i) => i switch
        {
            1 => checking,
            2 => 10_100_000,
            4 => 150_000,
            _ => 1_000_000,
        };
        long Savings(int i) => coins.GetMonoCoinsBalance(sessions[i].UserId) ?? 0;
        EntityUid alternate = default, chute = default;
        int Balance(int i) => ((HumanoidCharacterProfile) prefs.GetPreferences(sessions[i].UserId).Characters[slots[i]]).BankBalance;
        int Held(int i) => bank.ViperHold(sessions[i].UserId, slots[i]);
        void Read(int i)
        {
            var at = new EntityCoordinates(grail, 2.5f, 2.5f);
            if (i == 1)
            {
                var who = contracts.HolderOf(thief)!.Value;
                var chips = em.System<StackSystem>().SpawnMultiple("Telecrystal", 6, at).Single();
                hands.PickupOrDrop(thief, chips);
                var request = new TraderActionEvent(rook, thief, TraderAction.Hollow, "skimmer");
                contracts.GrantStanding(who, "WGContractorHollow", 749);
                em.EventBus.RaiseLocalEvent(rook, ref request);
                Assert.That(em.GetComponent<StackComponent>(chips).Count, Is.EqualTo(6));
                contracts.GrantStanding(who, "WGContractorHollow", 1);
                request = new TraderActionEvent(rook, thief, TraderAction.Hollow, "skimmer");
                em.EventBus.RaiseLocalEvent(rook, ref request);
                Assert.That(em.GetComponent<StackComponent>(chips).Count, Is.EqualTo(1));
                tool = hands.EnumerateHeld(thief).Single(id => em.HasComponent<WGBlackwireSkimmerComponent>(id));
                hands.TryDrop(thief, chips);
                hands.TryDrop(thief, tool);
            }
            else
                tool = em.SpawnAttachedTo("WGBlackwireSkimmer", at);
            hands.PickupOrDrop(thief, tool);
            pda = em.SpawnAttachedTo("PassengerPDA", at);
            var device = em.GetComponent<PdaComponent>(pda);
            device.PdaOwner = bodies[i];
            em.System<IdCardOwnerSystem>().Stamp(device.ContainedId!.Value, bodies[i]);
            hands.PickupOrDrop(thief, pda);
            Assert.That(hands.GetActiveItem(thief), Is.EqualTo(tool));
            Assert.That(hands.IsHolding(thief, pda), Is.True);
            em.EventBus.RaiseLocalEvent(tool, new UseInHandEvent(thief));
        }

        void VerifyToken(int i)
        {
            Assert.That(em.Deleted(tool), Is.True, "The read should consume the skimmer.");
            var (held, reserved) = i switch
            {
                1 => (bankPart, savingsPart),
                2 => (2_000_000, 0),
                4 => (50_000, 160_000),
                _ => throw new System.ArgumentOutOfRangeException(nameof(i)),
            };
            Assert.That(Held(i), Is.EqualTo(held));
            Assert.That(Savings(i), Is.EqualTo((i == 1 ? savings : 1_000_000) - reserved));
            token = hands.EnumerateHeld(thief).Single(id => em.HasComponent<WGBlackwireTokenComponent>(id));
            if (hands.IsHolding(thief, pda))
                hands.TryDrop(thief, pda);
            Assert.That(Balance(i), Is.EqualTo(StartingBalance(i)));
            Assert.That(bank.TryBankWithdraw(bodies[i], StartingBalance(i) - Held(i) + 1), Is.False);
            Assert.That(em.System<WGNarcoticHeatSystem>().Warrant(thief), Is.Not.Null);
            job = contracts.All.Single(c => c.Prototype == "WGContractBlackwire");
            // The recovery pays 15% of the actual hold, including at the cap.
            Assert.That(job.Reward, Is.EqualTo((held + reserved) * 15 / 100));
            Assert.That(contracts.Title(job), Does.Contain($"#{job.Id}"));
            Assert.That(em.GetComponent<MetaDataComponent>(token).EntityName, Does.Contain($"#{job.Id}"));
            Assert.That(contracts.Locked(contracts.HolderOf(thief), job, thief), Is.Not.Null);
            Assert.That(contracts.Locked(contracts.HolderOf(bodies[i]), job, bodies[i]), Is.Not.Null);
            Assert.That(contracts.View(job).Coordinates, Is.Null);
        }

        var cuffs = em.System<SharedCuffableSystem>();
        var transform = em.System<SharedTransformSystem>();
        EntityUid restraint = default;
        async Task Scan()
        {
            var target = bodies[4];
            await server.WaitAssertion(() =>
            {
                restraint = em.SpawnAttachedTo("Handcuffs", em.GetComponent<TransformComponent>(target).Coordinates);
                hands.PickupOrDrop(thief, restraint);
                Assert.That(cuffs.TryCuffing(thief, target, restraint), Is.True);
            });
            await pair.RunTicksSync(rate * 5);
            await server.WaitAssertion(() =>
            {
                Assert.That(cuffs.IsCuffed((target, em.GetComponent<CuffableComponent>(target))), Is.True);
                var at = em.GetComponent<TransformComponent>(target).Coordinates;
                em.EventBus.RaiseLocalEvent(tool, new AfterInteractEvent(thief, tool, target, at, true));
            });
        }

        void Release()
        {
            var target = bodies[4];
            cuffs.Uncuff(target, target, restraint);
            Assert.That(cuffs.IsCuffed((target, em.GetComponent<CuffableComponent>(target))), Is.False);
        }

        void Redeem()
        {
            var request = new TraderActionEvent(rook, thief, TraderAction.Hollow, "launder");
            em.EventBus.RaiseLocalEvent(rook, ref request);
            Assert.That(request.Handled, Is.True);
        }

        try
        {
            foreach (var i in new[] { 1, 2, 4 })
            {
                Task saved = Task.CompletedTask;
                await server.WaitPost(() => saved = coins.SetMonoCoinsBalanceAsync(sessions[i].UserId, i == 1 ? savings : 1_000_000));
                await saved;
            }

            await server.WaitAssertion(() =>
            {
                em.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
                central = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier"));
                grail = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, new Vector2(19000, 0), "Underground"));
                em.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
                alternate = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, new Vector2(2800, 0), "Hokkaido"));
                chute = em.SpawnAttachedTo("CargoChuteTradeMall", new EntityCoordinates(alternate, 2.5f, 3.5f));
                board = em.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(central, 3.5f, 2.5f));
                rook = em.SpawnAttachedTo("WGHollowFixer", new EntityCoordinates(grail, 2.5f, 3.5f));
                for (var i = 0; i < sessions.Length; i++)
                {
                    var session = sessions[i];
                    var data = prefs.GetPreferences(session.UserId);
                    var name = $"Wire {i}";
                    slots[i] = data.SelectedCharacterIndex;
                    var profile = (HumanoidCharacterProfile) data.SelectedCharacter;
                    prefs.SetProfile(session.UserId, slots[i], profile.WithName(name).WithBankBalance(StartingBalance(i))).Wait();
                    var body = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(i == 0 ? grail : central, 2.5f, 2.5f));
                    bodies[i] = body;
                    em.EnsureComponent<BankAccountComponent>(body);
                    var minds = em.System<SharedMindSystem>();
                    var mind = minds.CreateMind(session.UserId, name);
                    minds.TransferTo(mind.Owner, body);
                    em.System<SharedRoleSystem>().MindAddJobRole(mind.Owner, silent: true, jobPrototype: i switch
                    {
                        5 => "SecurityGuard",
                        6 => "StationRepresentative",
                        _ => SharedGameTicker.FallbackOverflowJob,
                    });
                }
                server.PlayerMan.SetAttachedEntity(sessions[5], null);
                server.PlayerMan.SetAttachedEntity(sessions[6], null);
                thief = bodies[0];
            });
            await pair.RunTicksSync(5);
            await PoolManager.WaitUntil(server, () => contracts.StandingLoaded(contracts.HolderOf(thief)!.Value));
            await server.WaitAssertion(() =>
            {
                foreach (var grid in new[] { central, grail, alternate })
                {
                    foreach (var tile in em.GetComponent<GridAtmosphereComponent>(grid).Tiles.Values)
                    {
#pragma warning disable RA0002 // Open station fixtures start in vacuum.
                        tile.Air = WolfmedIvDripTest.StationAir().Clone();
#pragma warning restore RA0002
                    }
                }
                Read(1);
            });
            await pair.RunTicksSync(rate * 32);
            await server.WaitAssertion(() =>
            {
                VerifyToken(1);
                Assert.That(job.JudgeUntil, Is.EqualTo(System.TimeSpan.Zero), "No officers on duty.");
                Redeem();
            });
            await pair.RunTicksSync(rate * 18);
            await server.WaitAssertion(() =>
            {
                Assert.That(Balance(1), Is.EqualTo(StartingBalance(1)), "Rook must wait for the two-minute delay.");
                if (savingsPart > 0)
                    Assert.That(coins.ReserveSavings(sessions[1].UserId, 1), Is.False);
                Assert.That(Balance(0), Is.EqualTo(1000000));
                Assert.That(contracts.TryAccept(bodies[3], job.Id, board), Is.Null);
                Assert.That(contracts.View(job).Coordinates, Is.Not.Null);
            });
            await pair.RunTicksSync(rate * 104);
            await server.WaitAssertion(() =>
            {
                if (savingsPart == 0)
                {
                    Redeem();
                    return;
                }

                transform.SetCoordinates(thief, new EntityCoordinates(alternate, 2.5f, 2.5f));
                var verb = em.System<SharedVerbSystem>().GetLocalVerbs(chute, thief, typeof(AlternativeVerb))
                    .Single(v => v.Text.Contains("Blackwire"));
                verb.Act!();
            });
            await pair.RunTicksSync(rate * 17);
            await server.WaitAssertion(() =>
            {
                Assert.That(Balance(0), Is.EqualTo(1_000_000 + bankPart + savingsPart - job.Reward));
                Assert.That(Balance(1), Is.EqualTo(checking - bankPart));
                Assert.That(Savings(1), Is.EqualTo(savings - savingsPart));
                Assert.That(coins.SavingsHold(sessions[1].UserId), Is.Zero);
                transform.SetCoordinates(thief, new EntityCoordinates(grail, 2.5f, 2.5f));
                Assert.That(Held(1), Is.Zero);
                Assert.That(em.Deleted(token), Is.True);
                Assert.That(job.Status, Is.EqualTo(WGContractStatus.Void));
                server.PlayerMan.SetAttachedEntity(sessions[5], bodies[5]);
                server.PlayerMan.SetAttachedEntity(sessions[6], bodies[6]);
                hands.PickupOrDrop(bodies[5], em.SpawnAttachedTo("SecurityGuardPDA", em.GetComponent<TransformComponent>(bodies[5]).Coordinates));
                Read(2);
            });
            await pair.RunTicksSync(rate * 32);
            await server.WaitAssertion(() =>
            {
                VerifyToken(2);
                Assert.That(contracts.TryAccept(bodies[3], job.Id, board), Does.Contain("Judges only"));
                Assert.That(contracts.TakeDispatch(bodies[3], job.Id), Is.Not.Null);
                Assert.That(bench.State(bodies[3]).Dispatch, Is.Empty);
                foreach (var officer in bodies.Skip(5))
                {
                    var call = bench.State(officer).Dispatch.Single(c => c.Id == job.Id);
                    Assert.That(call.Signal, Is.Not.Null);
                    Assert.That(call.Locked, Is.Null);
                    Assert.That(call.Taken, Is.False);
                }
            });
            await pair.RunTicksSync(rate * 61);
            await server.WaitAssertion(() =>
            {
                Assert.That(contracts.TryAccept(bodies[3], job.Id, board), Is.Null);
                var assigned = bench.State(bodies[5]).Dispatch.Single(c => c.Id == job.Id);
                Assert.That(assigned.Taken, Is.True);
                Assert.That(assigned.Signal, Is.EqualTo(contracts.View(job).Coordinates));
                Assert.That(contracts.TakeDispatch(bodies[5], job.Id), Is.Not.Null);
                hands.TryDrop(thief, token);
                hands.PickupOrDrop(bodies[3], token);
                Assert.That(hands.IsHolding(bodies[3], token), Is.True);
            });
            await pair.RunTicksSync(rate * 4);
            await server.WaitAssertion(() =>
            {
                Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));
                Assert.That(Held(2), Is.Zero);
                Assert.That(bench.State(bodies[5]).Dispatch.Any(c => c.Id == job.Id), Is.False);
                Assert.That(Balance(2), Is.EqualTo(StartingBalance(2)));
                Assert.That(em.Deleted(token), Is.True);
                var at = new EntityCoordinates(grail, 2.5f, 2.5f);
                transform.SetCoordinates(bodies[4], at);
                tool = em.SpawnAttachedTo("WGBlackwireSkimmer", at);
                hands.PickupOrDrop(thief, tool);
            });
            await Scan();
            await pair.RunTicksSync(rate * 5);
            await server.WaitAssertion(Release);
            await pair.RunTicksSync(rate * 6);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.GetComponent<WGBlackwireSkimmerComponent>(tool).Scan, Is.Null, "Uncuffing interrupts the read.");
                Assert.That(Held(4), Is.Zero);
            });
            await Scan();
            await pair.RunTicksSync(rate * 11);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.GetComponent<WGBlackwireSkimmerComponent>(tool).Scan, Is.Not.Null);
                Release();
                hands.TryDrop(thief, tool);
            });
            await pair.RunTicksSync(rate * 31);
            await server.WaitAssertion(() =>
            {
                Assert.That(Held(4), Is.Zero, "Dropping the reader cancels processing.");
                Assert.That(em.GetComponent<WGBlackwireSkimmerComponent>(tool).Scan, Is.Null);
                hands.PickupOrDrop(thief, tool);
            });
            await Scan();
            await pair.RunTicksSync(rate * 11);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.GetComponent<WGBlackwireSkimmerComponent>(tool).Scan, Is.Not.Null);
                Assert.That(Held(4), Is.Zero, "A scan alone cannot freeze funds.");
                Release();
                transform.SetCoordinates(bodies[4], new EntityCoordinates(central, 2.5f, 2.5f));
                transform.SetCoordinates(thief, new EntityCoordinates(grail, 3.5f, 2.5f));
            });
            await pair.RunTicksSync(rate * 26);
            await server.WaitAssertion(() => Assert.That(Held(4), Is.Zero));
            await pair.RunTicksSync(rate * 5);
            await server.WaitAssertion(() =>
            {
                VerifyToken(4);
                server.PlayerMan.SetAttachedEntity(sessions[5], null);
                Assert.That(contracts.TryAccept(bodies[3], job.Id, board), Does.Contain("Judges only"), "Overseer still on duty.");
                server.PlayerMan.SetAttachedEntity(sessions[6], null);
                Assert.That(contracts.Locked(contracts.HolderOf(bodies[3]), job, bodies[3]), Is.Null);
                server.PlayerMan.SetAttachedEntity(sessions[6], bodies[6]);
                Assert.That(contracts.Locked(contracts.HolderOf(bodies[3]), job, bodies[3]), Is.Null, "A public call must stay public.");
                Assert.That(contracts.TakeDispatch(bodies[6], job.Id), Is.Null);
                var atm = em.SpawnAttachedTo("ComputerBankATM", new EntityCoordinates(central, 2.5f, 3.5f));
                em.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(atm);
                contracts.RequestReversal(atm, bodies[4]);
            });
            await pair.RunTicksSync(rate * 298);
            await server.WaitAssertion(() =>
            {
                Assert.That(Held(4), Is.EqualTo(50_000));
                Assert.That(Savings(4), Is.EqualTo(840_000));
            });
            await pair.RunTicksSync(rate * 5);
            await server.WaitAssertion(() =>
            {
                Assert.That(Held(4), Is.Zero);
                Assert.That(Balance(4), Is.EqualTo(150_000));
                Assert.That(Savings(4), Is.EqualTo(1_000_000));
                Assert.That(em.Deleted(token), Is.True);
                Assert.That(contracts.Get(job.Id), Is.Null);
                Read(4);
            });
            await pair.RunTicksSync(rate * 32);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.Deleted(tool), Is.False, "A second skim must be refused without consuming the tool.");
                Assert.That(Held(4), Is.Zero);
            });
        }
        finally
        {
            await PoolManager.WaitUntil(server, () => contracts.SavesComplete);
            await server.RemoveAllDummySessions();
        }
        await pair.CleanReturnAsync();
    }
}
