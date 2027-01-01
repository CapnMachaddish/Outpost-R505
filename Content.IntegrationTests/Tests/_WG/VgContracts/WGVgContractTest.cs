#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.VgContracts;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.IntegrationTests.Tests._WG.Roles;
using Content.Server._WG.Contracts;
using Content.Server.Database;
using Robust.Shared.Network;
using Content.Server._WG.Newbie;
using Content.Server._WG.PdaStorage;
using Content.Server._WG.Shipyard;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.VgContracts;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Systems;
using Content.Server.CartridgeLoader;
using Content.Server.Power.Components;
using Content.Server.Preferences.Managers;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Mono.CCVar;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.PdaStorage;
using Content.Shared._WG.PdaStorage.Prototypes;
using Content.Shared._WG.VgContracts;
using Content.Shared.CartridgeLoader;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.VgContracts;

/// <summary>
/// The Viper Group's contract book: who may see and do what, where the money goes in each pay mode, and when a
/// cull, a hull or an extraction counts as done.
/// </summary>
[TestFixture]
[TestOf(typeof(WGVgContractSystem))]
public sealed partial class WGVgContractTest
{
    private const string Pda = "PassengerPDA";
    private const string Job = "Contractor";

    /// <summary>One player in a test: a session, a named character with a bank, a body, and a PDA with the app.</summary>
    private sealed class Party
    {
        public ICommonSession Session = default!;
        public string Name = string.Empty;
        public EntityUid Body;
        public EntityUid Mind;
        public EntityUid Pda;
        public EntityUid App;
        public bool Dummy;
        public int Slot;
        public HumanoidCharacterProfile? Original;

        public WGContractHolder Holder => new(Session.UserId, Name);
    }

    /// <summary>A test map with a cast of players on it, each carrying the app.</summary>
    private sealed class Scene
    {
        public TestPair Pair = default!;
        public WGVgContractSystem Book = default!;
        public IServerPreferencesManager Prefs = default!;
        public TestMapData Map = default!;
        public readonly List<Party> Cast = new();
        public readonly List<EntityUid> Spawned = new();
        public float NewbieHours;

        public RobustIntegrationTest.ServerIntegrationInstance Server => Pair.Server;
        public IEntityManager Em => Pair.Server.EntMan;

        public static async Task<Scene> Start(TestPair pair, params (string Name, int Balance, bool Viper)[] cast)
        {
            var scene = new Scene
            {
                Pair = pair,
                Book = pair.Server.System<WGVgContractSystem>(),
                Prefs = pair.Server.ResolveDependency<IServerPreferencesManager>(),
            };
            scene.Map = await pair.CreateTestMap();
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Book.All, Is.Empty, "The book carried contracts over from an earlier test.");
                // Room for the whole cast to stand on the grid.
                DrydockTest.SetFloor(pair, scene.Map.Grid, 8);
                // Dummy players have no playtime and would all count as new. A test that wants one sets this back.
                scene.NewbieHours = scene.Server.CfgMan.GetCVar(WGNewbieCVars.Hours);
                scene.Server.CfgMan.SetCVar(WGNewbieCVars.Hours, 0f);
            });

            var sessions = await scene.Server.AddDummySessions(cast.Length);
            await PoolManager.WaitUntil(scene.Server, () => sessions.All(s => scene.Prefs.HavePreferencesLoaded(s)));
            for (var i = 0; i < cast.Length; i++)
            {
                await scene.Join(sessions[i], cast[i].Name, cast[i].Balance, cast[i].Viper, dummy: true);
            }

            return scene;
        }

        /// <summary>Puts a player in the scene as a named character with a bank balance, a body and a PDA with the app.</summary>
        public async Task<Party> Join(ICommonSession session, string name, int balance, bool viper, bool dummy, string? job = Job)
        {
            var party = new Party { Session = session, Name = name, Dummy = dummy };
            await Server.WaitPost(() =>
            {
                var prefs = Prefs.GetPreferences(session.UserId);
                party.Slot = prefs.SelectedCharacterIndex;
                party.Original = (HumanoidCharacterProfile) prefs.SelectedCharacter;
                Prefs.SetProfile(session.UserId, party.Slot, party.Original.WithName(name).WithBankBalance(balance)).Wait();

                party.Body = Em.SpawnAtPosition("MobHuman", new EntityCoordinates(Map.Grid, 0.5f + Cast.Count * 0.5f, 0.5f));
                Em.System<MetaDataSystem>().SetEntityName(party.Body, name);
                Em.EnsureComponent<BankAccountComponent>(party.Body);
                if (viper)
                    Em.EnsureComponent<CompanyComponent>(party.Body).CompanyName = WGVgContractSystem.ViperCompany;

                var minds = Em.System<SharedMindSystem>();
                party.Mind = minds.CreateMind(session.UserId, name);
                minds.TransferTo(party.Mind, party.Body);
                // A character who joined through the lobby holds a job, which is what puts their name on the form's list.
                if (job != null)
                    Em.System<SharedRoleSystem>().MindAddJobRole(party.Mind, silent: true, jobPrototype: job);

                party.Pda = Em.SpawnAtPosition(Pda, Map.GridCoords);
                Assert.That(Em.System<InventorySystem>().TryEquip(party.Body, party.Pda, "id", silent: true, force: true),
                    $"{name} could not wear a PDA.");
                var cartridges = Em.System<CartridgeLoaderSystem>();
                Assert.That(cartridges.InstallProgram(party.Pda, WGVgContractSystem.Cartridge), $"The app did not install on {name}'s PDA.");
                Assert.That(cartridges.TryGetProgram<WGVgContractsCartridgeComponent>(party.Pda, out var app, out _));
                party.App = app!.Value;
                cartridges.ActivateProgram(party.Pda, party.App);
            });
            Cast.Add(party);
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(session.AttachedEntity, Is.EqualTo(party.Body), $"{name} does not play their body.");
                Assert.That(Em.System<WGContractSystem>().HolderOf(party.Body), Is.EqualTo(party.Holder));
                Assert.That(Book.IsViper(party.Body), Is.EqualTo(viper));
            });
            return party;
        }

        public Party this[int index] => Cast[index];

        public int Bank(Party who)
        {
            return ((HumanoidCharacterProfile) Prefs.GetPreferences(who.Session.UserId).Characters[who.Slot]).BankBalance;
        }

        public int Total => Cast.Sum(Bank);

        public void SetBank(Party who, int balance)
        {
            var profile = (HumanoidCharacterProfile) Prefs.GetPreferences(who.Session.UserId).Characters[who.Slot];
            Prefs.SetProfile(who.Session.UserId, who.Slot, profile.WithBankBalance(balance)).Wait();
        }

        /// <summary>Sends a cartridge message as the PDA would, from one player through a PDA that may be another's.</summary>
        public void Send(Party who, CartridgeMessageEvent message, Party? through = null)
        {
            var device = through ?? who;
            message.LoaderUid = Em.GetNetEntity(device.Pda);
            message.Actor = who.Body;
            message.User = who.Body;
            Em.EventBus.RaiseLocalEvent(device.App, message);
        }

        public void Act(Party who, WGVgContractAction action, int id, int amount = 0, string text = "", Party? through = null)
        {
            var view = Book.Get(id);
            if (action == WGVgContractAction.Accept)
                amount = view?.Price ?? 0;
            if (action == WGVgContractAction.Agree)
                amount = view?.Quote ?? 0;
            Send(who, new WGVgContractActionMessage(action, id, amount, text, view?.Revision ?? 0), through);
        }

        /// <summary>Posts a custom contract through the app and returns its id, or 0 if it was refused.</summary>
        public int PostCustom(Party client, int price, WGVgPayMode mode, string title = "Escort the convoy")
        {
            var before = Book.All.Select(c => c.Id).ToHashSet();
            Send(client, new WGVgContractPostMessage
            {
                Kind = WGVgContractKind.Custom, PayMode = mode, Price = price, Title = title, Details = "To the letter.",
            });
            return Book.All.Select(c => c.Id).FirstOrDefault(id => !before.Contains(id));
        }

        public int PostPeople(Party client, WGVgContractKind kind, int price, WGVgPayMode mode, params string[] names)
        {
            var before = Book.All.Select(c => c.Id).ToHashSet();
            Send(client, new WGVgContractPostMessage { Kind = kind, PayMode = mode, Price = price, People = names.ToList() });
            return Book.All.Select(c => c.Id).FirstOrDefault(id => !before.Contains(id));
        }

        public int PostShips(Party client, int price, WGVgPayMode mode, params EntityUid[] ships)
        {
            var before = Book.All.Select(c => c.Id).ToHashSet();
            Send(client, new WGVgContractPostMessage
            {
                Kind = WGVgContractKind.Hull, PayMode = mode, Price = price, Ships = ships.Select(s => Em.GetComponent<MetaDataComponent>(s).EntityName).ToList(),
            });
            return Book.All.Select(c => c.Id).FirstOrDefault(id => !before.Contains(id));
        }

        public EntityUid Track(EntityUid uid)
        {
            Spawned.Add(uid);
            return uid;
        }

        /// <summary>Empties the book the way a round restart does, and takes the cast out again.</summary>
        public async Task End()
        {
            await Server.WaitPost(() =>
            {
                typeof(WGVgContractSystem).GetMethod("OnRoundRestart", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(Book, new object[] { new RoundRestartCleanupEvent() });
                Assert.That(Book.All, Is.Empty, "A round restart left contracts on the book.");
                Assert.That(Book.Earned, Is.Zero, "A round restart left the Group's take standing.");
                foreach (var party in Cast)
                {
                    Assert.That(Book.IsBetrayer(party.Holder), Is.False, "A round restart left a betrayer marked.");
                    if (!party.Dummy && party.Original != null)
                        Prefs.SetProfile(party.Session.UserId, party.Slot, party.Original).Wait();
                }

                foreach (var uid in Spawned.Concat(Cast.SelectMany(p => new[] { p.Pda, p.Body })))
                {
                    if (Em.EntityExists(uid))
                        Em.DeleteEntity(uid);
                }
            });
            await Server.RemoveAllDummySessions();
            await Server.WaitPost(() => Server.CfgMan.SetCVar(WGNewbieCVars.Hours, NewbieHours));
            await Pair.RunTicksSync(2);
        }
    }

    /// <summary>Each pay mode moves the right sum at the right moment, and no thaler is made or lost on the way.</summary>
    [Test]
    public async Task CustomContractsPayByTheirMode()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 0, true));
        var (client, viper) = (scene[0], scene[1]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var total = scene.Total;

                // Everything before: the whole price moves at the signing and the report closes it.
                var before = scene.PostCustom(client, 1001, WGVgPayMode.Before);
                Assert.That(before, Is.Not.Zero, "The post was refused.");
                Assert.That(scene.Bank(client), Is.EqualTo(100_000), "Posting charged the client.");
                scene.Act(viper, WGVgContractAction.Accept, before);
                Assert.That(scene.Book.Get(before)!.Status, Is.EqualTo(WGVgContractStatus.Active));
                Assert.That(scene.Bank(viper), Is.EqualTo(1001));
                Assert.That(scene.Bank(client), Is.EqualTo(100_000 - 1001));
                scene.Act(viper, WGVgContractAction.JobDone, before);
                Assert.That(scene.Book.Get(before)!.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Total, Is.EqualTo(total));

                // Half and half: the larger half of an odd price first, the rest on the client's confirmation.
                var half = scene.PostCustom(client, 1001, WGVgPayMode.Half);
                Assert.That(half, Is.Not.Zero, "The second post was refused.");
                Assert.That(scene.Book.Accept(viper.Body, half), Is.Null);
                Assert.That(scene.Bank(viper), Is.EqualTo(1001 + 501));
                scene.Act(viper, WGVgContractAction.JobDone, half);
                Assert.That(scene.Book.Get(half)!.Status, Is.EqualTo(WGVgContractStatus.Awaiting));
                Assert.That(scene.Bank(viper), Is.EqualTo(1001 + 501), "The rest moved before the client confirmed.");
                scene.Act(viper, WGVgContractAction.Confirm, half);
                Assert.That(scene.Book.Get(half)!.Status, Is.EqualTo(WGVgContractStatus.Awaiting), "A Viper confirmed for the client.");
                scene.Act(client, WGVgContractAction.Confirm, half);
                Assert.That(scene.Book.Get(half)!.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Bank(viper), Is.EqualTo(2002));
                Assert.That(scene.Total, Is.EqualTo(total));

                // Everything when done: nothing at the signing.
                var after = scene.PostCustom(client, 1001, WGVgPayMode.After);
                scene.Act(viper, WGVgContractAction.Accept, after);
                Assert.That(scene.Bank(viper), Is.EqualTo(2002));
                scene.Act(viper, WGVgContractAction.JobDone, after);
                scene.Act(client, WGVgContractAction.Confirm, after);
                Assert.That(scene.Bank(viper), Is.EqualTo(3003));
                Assert.That(scene.Bank(client), Is.EqualTo(100_000 - 3003));
                Assert.That(scene.Book.Earned, Is.EqualTo(3003));
                Assert.That(scene.Total, Is.EqualTo(total));
                Assert.That(scene.Book.All.All(c => !c.Live), "A paid contract stayed on the book as live.");

                // The highest price is quoted, reserved at signing and paid in full.
                scene.SetBank(client, WGVgContractRules.MaxPrice);
                total = scene.Total;
                var dearest = scene.PostCustom(client, 1_000, WGVgPayMode.Secured);
                Assert.That(scene.Book.Quote(viper.Body, dearest, WGVgContractRules.MaxPrice + 1), Is.Not.Null);
                Assert.That(scene.Book.Quote(viper.Body, dearest, WGVgContractRules.MaxPrice), Is.Null);
                scene.Act(client, WGVgContractAction.Agree, dearest);
                Assert.That(scene.Book.Get(dearest)!.Price, Is.EqualTo(20_000_000));
                scene.Act(viper, WGVgContractAction.Accept, dearest);
                Assert.That(scene.Book.Get(dearest)!.Reserved, Is.EqualTo(20_000_000));
                Assert.That(scene.Bank(viper), Is.EqualTo(3003), "A secured price moved at signing.");
                scene.Act(viper, WGVgContractAction.JobDone, dearest);
                scene.Act(client, WGVgContractAction.Confirm, dearest);
                Assert.That(scene.Book.Get(dearest)!.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Bank(viper), Is.EqualTo(20_003_003));
                Assert.That(scene.Bank(client), Is.Zero);
                Assert.That(scene.Total, Is.EqualTo(total));

                // The round's take adds up over several payments at the highest price.
                for (var i = 0; i < 2; i++)
                {
                    scene.SetBank(client, WGVgContractRules.MaxPrice);
                    var more = scene.PostCustom(client, WGVgContractRules.MaxPrice, WGVgPayMode.Before);
                    scene.Act(viper, WGVgContractAction.Accept, more);
                    scene.Act(viper, WGVgContractAction.JobDone, more);
                }

                Assert.That(scene.Book.Earned, Is.EqualTo(60_003_003));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    // Who gets the app, what may be posted and signed, and who is shown what.

    private static readonly ProtoId<PdaAppPrototype> StoreListing = "VgContracts";

    /// <summary>The app is a Utility download for any PDA: it installs through the store and comes off again.</summary>
    [Test]
    public async Task TheStoreInstallsAndRemovesTheApp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cartridges = em.System<CartridgeLoaderSystem>();

        EntityUid pda = default;
        EntityUid store = default;
        await server.WaitPost(() =>
        {
            pda = em.Spawn(Pda, MapCoordinates.Nullspace);
            store = cartridges.GetInstalled(pda).First(uid => em.HasComponent<PdaStoreCartridgeComponent>(uid));
            cartridges.ActivateProgram(pda, store);
        });

        await server.WaitAssertion(() =>
        {
            var app = server.ProtoMan.Index(StoreListing);
            Assert.That(app.Category.Id, Is.EqualTo("pdaUtility"));
            Assert.That(app.AvailableInStore, Is.True);
            Assert.That(app.DownloadAccess, Is.Empty, "The app is for every faction.");
            Assert.That(app.Program, Is.EqualTo(WGVgContractSystem.Cartridge));
            Assert.That(cartridges.HasProgram<WGVgContractsCartridgeComponent>(pda), Is.False, "A stock PDA came with the app.");
            em.EventBus.RaiseLocalEvent(pda, new CartridgeUiMessage(new PdaStoreMessage(PdaStoreAction.Install, "VgContracts")));
        });

        await pair.RunTicksSync(120);
        EntityUid installed = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(cartridges.TryGetProgram<WGVgContractsCartridgeComponent>(pda, out var program, out _), Is.True,
                "The download did not install the app.");
            installed = program!.Value;
            em.EventBus.RaiseLocalEvent(pda, new CartridgeUiMessage(
                new PdaStoreMessage(PdaStoreAction.Uninstall, program: em.GetNetEntity(installed))));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(cartridges.HasProgram<WGVgContractsCartridgeComponent>(pda), Is.False, "The app could not be removed.");
            em.DeleteEntity(pda);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone who spawns into a Viper job finds the app on the PDA that job issues. Another job does not.</summary>
    [TestCase("VGInfanteer", true)]
    [TestCase("VGCommander", true)]
    [TestCase("Contractor", false)]
    public async Task ViperJobsSpawnWithTheApp(string job, bool expected)
    {
        // Dirty: a faked spawn stays recorded by other systems until the round restarts.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        await server.WaitAssertion(() =>
        {
            var station = em.Spawn(null, MapCoordinates.Nullspace);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var mob = em.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>(job), profile, null);
            Assert.That(em.System<InventorySystem>().TryGetSlotEntity(mob, "id", out var worn), Is.True, $"{job} spawned with no PDA.");
            Assert.That(em.HasComponent<CartridgeLoaderComponent>(worn), Is.True, $"{job} wears no PDA in the ID slot.");
            var cartridges = em.System<CartridgeLoaderSystem>();
            Assert.That(cartridges.HasProgram<WGVgContractsCartridgeComponent>(worn!.Value), Is.False, "The PDA prototype already had the app.");

            em.EventBus.RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(mob, session, job, false, true, 1, station, profile), true);

            Assert.That(cartridges.HasProgram<WGVgContractsCartridgeComponent>(worn.Value, installedOnly: true), Is.EqualTo(expected));
            // The same spawn puts the job's company on the body, which is what the book asks of a Viper.
            Assert.That(em.TryGetComponent<CompanyComponent>(mob, out var company) && company.CompanyName == WGVgContractSystem.ViperCompany,
                Is.EqualTo(expected), $"{job}: the spawn left the body in the wrong company.");
            em.DeleteEntity(mob);
            em.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Viper cyborg carries the app in its own built-in PDA.</summary>
    [Test]
    public async Task ViperCyborgsSpawnWithTheApp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        await server.WaitAssertion(() =>
        {
            var station = em.Spawn(null, MapCoordinates.Nullspace);
            var borg = em.SpawnAtPosition("PlayerBorgWGViperGroup", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            em.EventBus.RaiseLocalEvent(borg, new PlayerSpawnCompleteEvent(borg, session, "WGViperBorg", false, true, 1, station, profile), true);
            Assert.That(em.System<CartridgeLoaderSystem>().HasProgram<WGVgContractsCartridgeComponent>(borg, installedOnly: true), Is.True);
            em.DeleteEntity(borg);
            em.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The Vipers can name their own price, which binds nobody until the client agrees. Nothing a signing would
    /// need can be done by someone who is not a Viper, and a signing the client cannot cover moves no money.
    /// </summary>
    [Test]
    public async Task TermsAreAgreedBeforeTheSigning()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 5_000, true), ("Vic Viper", 0, true), ("Pat Poor", 2_000, false));
        var (client, viper, second, poor) = (scene[0], scene[1], scene[2], scene[3]);
        var kept = 0;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var total = scene.Total;
                var id = scene.PostCustom(client, 10_000, WGVgPayMode.Half);
                var contract = scene.Book.Get(id)!;

                // Only a Viper quotes or signs, and only the client agrees.
                scene.Act(client, WGVgContractAction.Quote, id, 50_000);
                scene.Act(poor, WGVgContractAction.Accept, id);
                Assert.That(contract.Quote, Is.Zero, "Someone who is not a Viper quoted.");
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Open), "Someone who is not a Viper signed.");

                scene.Act(viper, WGVgContractAction.Quote, id, 30_001);
                Assert.That(contract.Quote, Is.EqualTo(30_001));
                Assert.That(contract.Price, Is.EqualTo(10_000), "A quote changed the price before the client agreed.");
                scene.Act(viper, WGVgContractAction.Agree, id);
                scene.Act(poor, WGVgContractAction.Agree, id);
                Assert.That(contract.Price, Is.EqualTo(10_000), "Someone other than the client agreed to the quote.");
                scene.Send(client, new WGVgContractActionMessage(WGVgContractAction.Agree, id, 30_001, revision: contract.Revision - 1));
                scene.Send(client, new WGVgContractActionMessage(WGVgContractAction.Agree, id, 31_000, revision: contract.Revision));
                Assert.That(contract.Price, Is.EqualTo(10_000), "The client accepted terms they never saw.");
                scene.Act(client, WGVgContractAction.Agree, id);
                Assert.That(contract.Price, Is.EqualTo(30_001));
                Assert.That(contract.Quote, Is.Zero);
                Assert.That(scene.Total, Is.EqualTo(total), "Talking about the price moved money.");

                // The signing freezes the terms and pays the signer the half that falls before.
                scene.Act(viper, WGVgContractAction.Accept, id);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Active));
                Assert.That(contract.SignerName, Does.Contain("Vera Viper"));
                Assert.That(scene.Bank(viper), Is.EqualTo(5_000 + 15_001));
                scene.Act(second, WGVgContractAction.Quote, id, 90_000);
                scene.Act(second, WGVgContractAction.Accept, id);
                scene.Act(client, WGVgContractAction.Withdraw, id);
                Assert.That(contract.Quote, Is.Zero, "A signed contract took a new quote.");
                Assert.That(contract.Signer, Is.EqualTo(viper.Holder), "A signed contract was signed again.");
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Active), "A signed contract was withdrawn.");

                // Only the signer reports the job done.
                scene.Act(second, WGVgContractAction.JobDone, id);
                scene.Act(client, WGVgContractAction.JobDone, id);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Active));

                // A cull on a Viper is kept from that Viper, who is told no more than any other target.
                var inside = scene.PostPeople(client, WGVgContractKind.Cull, 2_000, WGVgPayMode.Before, "Vic Viper");
                Assert.That(inside, Is.Not.Zero);
                Assert.That(scene.Book.Book(viper.Body).Board.Select(c => c.Id), Does.Contain(inside));
                Assert.That(scene.Book.Book(second.Body).Board.Select(c => c.Id), Does.Not.Contain(inside), "A Viper was shown the cull on them.");
                Assert.That(scene.Book.Book(second.Body, inside).Open, Is.Zero);
                Assert.That(scene.Book.Accept(second.Body, inside), Is.Not.Null, "A Viper signed the cull on them.");
                Assert.That(scene.Book.Quote(second.Body, inside, 9_000), Is.Not.Null);
                Assert.That(scene.Book.Say(second.Body, inside, "Who wants me dead?"), Is.Not.Null);
                Assert.That(scene.Book.ViperPdas(scene.Book.Get(inside)!), Does.Contain(viper.Pda).And.Not.Contain(second.Pda),
                    "A notice of the cull on them went to the Viper it names.");
                Assert.That(scene.Book.Get(inside)!.Status, Is.EqualTo(WGVgContractStatus.Open));
                Assert.That(scene.Book.Withdraw(client.Body, inside), Is.Null);

                // A Viper is a client like any other, but does not sign their own work.
                var own = scene.PostCustom(viper, 1_000, WGVgPayMode.Before, "Find my rifle");
                Assert.That(own, Is.Not.Zero);
                Assert.That(scene.Book.Accept(viper.Body, own), Is.Not.Null, "A Viper signed their own contract.");
                Assert.That(scene.Book.Accept(second.Body, own), Is.Null);
                Assert.That(scene.Bank(second), Is.EqualTo(1_000));

                // A client is held to what they could cover when they posted.
                Assert.That(scene.PostCustom(poor, 2_001, WGVgPayMode.Before), Is.Zero, "A post the client could not cover went up.");
                var thin = scene.PostCustom(poor, 2_000, WGVgPayMode.Before);
                Assert.That(thin, Is.Not.Zero);
                scene.SetBank(poor, 500);
                var before = scene.Total;
                Assert.That(scene.Book.Accept(viper.Body, thin), Is.Not.Null, "A signing went through unpaid.");
                Assert.That(scene.Book.Get(thin)!.Status, Is.EqualTo(WGVgContractStatus.Open));
                Assert.That(scene.Book.Get(thin)!.Signer, Is.Null);
                Assert.That(scene.Total, Is.EqualTo(before), "A refused signing moved money.");

                // A client may have three contracts on the book, and prices keep to the limits.
                Assert.That(scene.PostCustom(client, WGVgContractRules.MinPrice - 1, WGVgPayMode.After), Is.Zero);
                Assert.That(scene.PostCustom(client, WGVgContractRules.MaxPrice + 1, WGVgPayMode.After), Is.Zero);
                Assert.That(scene.PostCustom(client, 1_000, WGVgPayMode.After, "   "), Is.Zero, "A contract with no title went up.");
                var dearest = scene.PostCustom(client, 20_000_000, WGVgPayMode.After);
                Assert.That(dearest, Is.Not.Zero, "A contract of twenty million was refused.");
                Assert.That(scene.Book.Get(dearest)!.Price, Is.EqualTo(20_000_000));
                Assert.That(scene.PostCustom(client, 1_000, WGVgPayMode.After), Is.Not.Zero);
                Assert.That(scene.PostCustom(client, 1_000, WGVgPayMode.After), Is.Zero, "A fourth live contract went up.");

                // An unsigned contract comes off the book at its client's word, and nobody else's.
                var open = scene.Book.All.Last(c => c.Client == client.Holder && c.Status == WGVgContractStatus.Open);
                scene.Act(viper, WGVgContractAction.Withdraw, open.Id);
                Assert.That(open.Live, Is.True, "A Viper withdrew a client's contract.");
                scene.Act(client, WGVgContractAction.Withdraw, open.Id);
                Assert.That(open.Closed, Is.EqualTo(WGVgCloseReason.Withdrawn));

                kept = scene.Book.All.First(c => c.Client == client.Holder && c.Live).Id;
                for (var i = 0; i < 2; i++)
                    Assert.That(scene.Book.Withdraw(client.Body, scene.PostCustom(client, 1_000, WGVgPayMode.After)), Is.Null);
                Assert.That(scene.PostCustom(client, 1_000, WGVgPayMode.After), Is.Zero, "A seventh post bypassed the cooldown.");

            });

            // The live job must survive a full history of withdrawn offers.
            for (var batch = 0; batch < 3; batch++)
            {
                await Pass(scene, 61);
                await scene.Server.WaitAssertion(() =>
                {
                    for (var i = 0; i < 6; i++)
                        Assert.That(scene.Book.Withdraw(client.Body, scene.PostCustom(client, 1_000, WGVgPayMode.After)), Is.Null);
                });
            }

            await scene.Server.WaitAssertion(() =>
            {
                var history = scene.Book.Book(client.Body).Mine;
                Assert.That(history, Has.Count.EqualTo(20));
                Assert.That(history.Select(c => c.Id), Does.Contain(kept));

                // Only Vipers get the Group's closed work: the last ten to close, whoever posted them.
                Assert.That(scene.Book.Book(client.Body).History, Is.Empty, "A client was sent the Group's history.");
                var closed = scene.Book.All.Where(c => !c.Live).Select(c => c.Id).OrderByDescending(id => id).ToList();
                Assert.That(closed, Has.Count.GreaterThan(WGVgContractRules.HistoryLength));
                var record = scene.Book.Book(viper.Body).History;
                Assert.That(record.Select(c => c.Id), Is.EqualTo(closed.Take(WGVgContractRules.HistoryLength)));
                Assert.That(record.All(c => c.Status == WGVgContractStatus.Closed), "A live contract was filed as history.");
                Assert.That(record.Select(c => c.Closed), Does.Contain(WGVgCloseReason.Withdrawn));
                Assert.That(scene.Book.Book(viper.Body, closed[0]).Open, Is.EqualTo(closed[0]), "A Viper could not open a closed contract.");

                // A closed contract is read only. No action or line from either side changes it or moves money.
                var shut = scene.Book.Get(closed[0])!;
                var (reason, paid, revision, lines, sum) = (shut.Closed, shut.Paid, shut.Revision, shut.Thread.Count, scene.Total);
                foreach (var action in Enum.GetValues<WGVgContractAction>().Where(a => a != WGVgContractAction.View))
                {
                    scene.Act(viper, action, shut.Id, 5_000, "Reopen it.");
                    scene.Act(client, action, shut.Id, 5_000, "Reopen it.");
                }

                Assert.That(scene.Book.Say(viper.Body, shut.Id, "Reopen it."), Is.Not.Null, "A closed contract took a line.");
                Assert.That((shut.Status, shut.Closed, shut.Paid, shut.Revision, shut.Thread.Count, shut.Signer),
                    Is.EqualTo((WGVgContractStatus.Closed, reason, paid, revision, lines, (WGContractHolder?) null)), "A closed contract was changed.");
                Assert.That(scene.Total, Is.EqualTo(sum), "A closed contract moved money.");

                // An older offer closes last and heads the history.
                var oldest = scene.Book.All.First(c => c.Client == client.Holder && c.Status == WGVgContractStatus.Open).Id;
                Assert.That(oldest, Is.LessThan(record.Min(c => c.Id)));
                Assert.That(scene.Book.Withdraw(client.Body, oldest), Is.Null);
                Assert.That(scene.Book.Book(viper.Body).History[0].Id, Is.EqualTo(oldest), "The history went by number, not by closing.");
                Assert.That(scene.Book.Book(client.Body, closed[0]).Open, Is.EqualTo(closed[0]), "A closed contract's page did not open from the history.");
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Tagged players use secured payment and can still request rescue.</summary>
    [Test]
    public async Task NewPlayersAreKeptOutOfHarm()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Nia New", 50_000, false), ("Vera Viper", 0, true), ("Ned New", 0, false));
        var (client, viper, target) = (scene[0], scene[1], scene[2]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                // Dummy players have no playtime, so with the rule's hours back on all three are new.
                scene.Server.CfgMan.SetCVar(WGNewbieCVars.Hours, 8f);
                Assert.That(scene.Em.System<WGNewbieTagSystem>().IsTagged(client.Session), Is.True, "The test's players are not tagged as new.");

                Assert.That(scene.Book.Book(client.Body).SecuredOnly, Is.True);
                Assert.That(scene.Book.DeliveredBook(client.Body, 0, WGVgContractKind.Cull).Choices, Does.Not.Contain("Ned New"));
                Assert.That(scene.Book.DeliveredBook(client.Body, 0, WGVgContractKind.Extraction).Choices,
                    Does.Contain("Ned New").And.Contain("Nia New"));
                var previous = scene.Server.CfgMan.GetCVar(CCVars.CrewManifestUnsecure);
                try
                {
                    scene.Server.CfgMan.SetCVar(CCVars.CrewManifestUnsecure, false);
                    Assert.That(scene.Book.DeliveredBook(client.Body, 0, WGVgContractKind.Extraction).Choices,
                        Is.EqualTo(new[] { "Nia New" }));
                }
                finally
                {
                    scene.Server.CfgMan.SetCVar(CCVars.CrewManifestUnsecure, previous);
                }

                Assert.That(scene.PostCustom(client, 2_000, WGVgPayMode.Half), Is.Zero, "A new player posted work they could come to owe.");
                Assert.That(scene.PostCustom(client, 2_000, WGVgPayMode.After), Is.Zero, "A new player posted work they could come to owe.");
                Assert.That(scene.PostCustom(client, 2_000, WGVgPayMode.Before), Is.Zero);
                Assert.That(scene.PostCustom(client, 2_000, WGVgPayMode.Secured), Is.Not.Zero);

                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 2_000, WGVgPayMode.Secured, "Ned New"), Is.Zero,
                    "A new player went on a cull list.");
                var rescue = scene.PostPeople(client, WGVgContractKind.Extraction, 2_000, WGVgPayMode.Secured, "Ned New", "Nia New");
                Assert.That(rescue, Is.Not.Zero, "A new player could not ask for a rescue.");
                Assert.That(scene.Book.Accept(viper.Body, rescue), Is.Null);
                Assert.That(scene.Bank(viper), Is.Zero);
                Assert.That(scene.Book.Get(rescue)!.Reserved, Is.EqualTo(2_000));

                scene.Server.CfgMan.SetCVar(WGNewbieCVars.Hours, 0f);
                Assert.That(scene.Book.Book(client.Body).SecuredOnly, Is.False);
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Command can assign an offer at dispatch. A dispute cannot be paid twice.</summary>
    [Test]
    public async Task DispatchAndArbitration()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 12_000, false), ("Vera Viper", 0, true), ("Vic Viper", 0, true));
        var (client, signer, officer) = (scene[0], scene[1], scene[2]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var roles = scene.Em.System<SharedRoleSystem>();
                roles.MindRemoveRole<JobRoleComponent>(officer.Mind);
                roles.MindAddJobRole(officer.Mind, silent: true, jobPrototype: "VGLieutenant");
                var id = scene.PostCustom(client, 6_000, WGVgPayMode.Secured);
                var board = scene.Track(scene.Em.SpawnAtPosition("WGContractBoardVG", scene.Map.GridCoords));
                Assert.That(scene.Book.CanDispatch(client.Body, board), Is.False);
                Assert.That(scene.Book.CanDispatch(signer.Body, board), Is.True);
                Assert.That(scene.Book.Say(client.Body, id, "Meet at Central."), Is.Null);
                Assert.That(scene.Book.Book(officer.Body).Board.Single().Unread, Is.True);
                Assert.That(scene.Book.DeliveredBook(officer.Body, id).Board.Single().Unread, Is.False);
                Assert.That(scene.Book.Book(officer.Body).Board.Single().Unread, Is.False);
                Assert.That(scene.Book.Assign(signer.Body, id, signer.Name), Is.Not.Null);
                Assert.That(scene.Book.Assign(officer.Body, id, signer.Name), Is.Null);
                Assert.That(scene.Book.Accept(officer.Body, id), Is.Not.Null);
                Assert.That(scene.Book.Accept(signer.Body, id), Is.Null);
                Assert.That(scene.Book.JobDone(signer.Body, id), Is.Null);
                Assert.That(scene.Book.Cancel(client.Body, id), Is.Null);
                Assert.That(scene.Book.ResolveDispute(id, true, "test"), Is.True);
                Assert.That(scene.Book.ResolveDispute(id, true, "test"), Is.False);
                Assert.That(scene.Bank(signer), Is.EqualTo(6_000));
                var rejected = scene.PostCustom(client, 5_000, WGVgPayMode.Secured);
                Assert.That(scene.Book.Accept(signer.Body, rejected), Is.Null);
                Assert.That(scene.Book.JobDone(signer.Body, rejected), Is.Null);
                Assert.That(scene.Book.ResolveDispute(rejected, false, "test"), Is.True);
                Assert.That(scene.Book.CanCover(client.Holder, 6_000), Is.True);
                Assert.That(scene.Total, Is.EqualTo(12_000));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A failed credit leaves the payer and every earlier recipient untouched.</summary>
    [Test]
    public async Task BankCommitsAllCrewSharesTogether()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var client = new NetUserId(Guid.NewGuid());
        var lead = new NetUserId(Guid.NewGuid());
        var mate = new NetUserId(Guid.NewGuid());
        HumanoidCharacterProfile profile = default!;
        await pair.Server.WaitPost(() => profile = HumanoidCharacterProfile.DefaultWithSpecies("Human"));
        await db.InitPrefsAsync(client, profile.WithBankBalance(10000), default);
        await db.InitPrefsAsync(lead, profile.WithBankBalance(0), default);

        async Task<int> Balance(NetUserId user)
        {
            var prefs = await db.GetPlayerPreferencesAsync(user, default);
            return ((HumanoidCharacterProfile) prefs!.Characters[0]).BankBalance;
        }

        var payments = new[]
        {
            new WGVgPayment(client, 0, -8001, 10000),
            new WGVgPayment(lead, 0, 4000, 0),
            new WGVgPayment(mate, 0, 4001, null),
        };
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveViperPaymentAsync(payments));
        Assert.That(await Balance(client), Is.EqualTo(10000));
        Assert.That(await Balance(lead), Is.Zero);

        await db.InitPrefsAsync(mate, profile.WithBankBalance(0), default);
        await db.SaveViperPaymentAsync(payments);
        Assert.That(await Balance(client), Is.EqualTo(1999));
        Assert.That(await Balance(lead), Is.EqualTo(4000));
        Assert.That(await Balance(mate), Is.EqualTo(4001));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveViperPaymentAsync(payments));
        Assert.That(await Balance(client), Is.EqualTo(1999));

        // Blackwire can settle a reserved offline slot. Only an explicit fee can account for a short credit.
        var debit = new WGVgPayment(client, 0, -1000, null);
        var credit = new WGVgPayment(lead, 0, 850, 4000);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveViperPaymentAsync(new[] { debit, credit }));
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.SaveViperPaymentAsync(new[] { debit, credit with { Fee = 150 } }));
        await db.SaveViperPaymentAsync(new[] { debit with { Fee = 150 }, credit });
        Assert.That(await Balance(client), Is.EqualTo(999));
        Assert.That(await Balance(lead), Is.EqualTo(4850));

        await db.SetMonoCoinsAsync(client, 1200);
        var savings = debit with { Fee = 150, FromSavings = true };
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveViperPaymentAsync(new[] { savings, credit }));
        Assert.That(await db.GetMonoCoinsAsync(client), Is.EqualTo(1200), "A stale recipient must roll back the debit.");
        await db.SaveViperPaymentAsync(new[] { savings, new WGVgPayment(lead, 0, 850, 4850) });
        Assert.That(await db.GetMonoCoinsAsync(client), Is.EqualTo(200));
        Assert.That(await Balance(client), Is.EqualTo(999));
        Assert.That(await Balance(lead), Is.EqualTo(5700));
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.SaveViperPaymentAsync(new[] { savings, new WGVgPayment(lead, 0, 850, 5700) }));
        Assert.That(await Balance(lead), Is.EqualTo(5700));

        // A stale credit must roll back both debits, including a checking leg smaller than the fee.
        var split = new[]
        {
            new WGVgPayment(client, 0, -5, 999),
            new WGVgPayment(client, 0, -195, null) { FromSavings = true, Fee = 30 },
            new WGVgPayment(lead, 0, 170, 5699),
        };
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveViperPaymentAsync(split));
        Assert.That(await Balance(client), Is.EqualTo(999));
        Assert.That(await db.GetMonoCoinsAsync(client), Is.EqualTo(200));
        Assert.That(await Balance(lead), Is.EqualTo(5700));
        split[2] = new WGVgPayment(lead, 0, 170, 5700);
        await db.SaveViperPaymentAsync(split);
        Assert.That(await Balance(client), Is.EqualTo(994));
        Assert.That(await db.GetMonoCoinsAsync(client), Is.EqualTo(5));
        Assert.That(await Balance(lead), Is.EqualTo(5870));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExpiryKeepsOnlyEarnedDebt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 10000, false), ("Vera Viper", 0, true), ("Fay Friend", 0, false));
        var (client, signer) = (scene[0], scene[1]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var id = scene.PostPeople(client, WGVgContractKind.Extraction, 2000, WGVgPayMode.After, "Cy Client", "Fay Friend");
                Assert.That(scene.Book.Accept(signer.Body, id), Is.Null);
                var contract = scene.Book.Get(id)!;
                contract.Targets[0].State = WGVgTargetState.Done;
                contract.Due = 1000;
                contract.Targets[1].State = WGVgTargetState.Review;
                contract.Expires = TimeSpan.Zero;
                Assert.That(scene.Book.Review(client.Body, id, 1, true), Is.Not.Null);
                Assert.That(scene.Book.Drop(signer.Body, id), Is.Not.Null);
                scene.Book.ExpireContracts();
                Assert.That(contract.Targets[1].State, Is.EqualTo(WGVgTargetState.Gone));
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Owed));
                Assert.That(scene.Book.Pay(client.Body, id), Is.Null);
                Assert.That(contract.Live, Is.False);
                Assert.That(scene.Bank(signer), Is.EqualTo(1000));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Holds protect the full sum until the client accepts or a dispute is resolved.</summary>
    [Test]
    public async Task SecuredWorkReservesOnlyAvailableMoney()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 10_000, false), ("Vera Viper", 0, true), ("Vic Viper", 0, true));
        var (client, signer, mate) = (scene[0], scene[1], scene[2]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var id = scene.PostCustom(client, 8_001, WGVgPayMode.Secured);
                Assert.That(scene.Book.Accept(signer.Body, id), Is.Null);
                var contract = scene.Book.Get(id)!;
                Assert.That(scene.Bank(client), Is.EqualTo(10_000));
                Assert.That(scene.Em.System<Content.Server._NF.Bank.BankSystem>().TryBankWithdraw(client.Body, 2_000), Is.False);
                Assert.That(scene.PostCustom(client, 2_000, WGVgPayMode.Secured), Is.Zero);
                Assert.That(scene.Book.JobDone(signer.Body, id), Is.Null);
                Assert.That(scene.Book.Cancel(client.Body, id), Is.Null);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Disputed));
                Assert.That(scene.Book.Collect(signer.Body, id), Is.Not.Null);
                Assert.That(scene.Book.Mark(mate.Body, id), Is.Not.Null);
                Assert.That(contract.Reserved, Is.EqualTo(8_001));
                var profile = (HumanoidCharacterProfile) scene.Prefs.GetPreferences(client.Session.UserId).Characters[client.Slot];
                scene.Prefs.SetProfile(client.Session.UserId, client.Slot, profile.WithName("Renamed Client")).Wait();
                Assert.That(scene.Book.UsesSlot(client.Session.UserId, client.Slot), Is.True);
                Assert.That(scene.Em.System<Content.Server._NF.Bank.BankSystem>().TryBankWithdraw(client.Body, 2000), Is.False);
                contract.Crew.Add(mate.Holder);
                Assert.That(scene.Book.Confirm(client.Body, id), Is.Null);
                Assert.That(scene.Bank(signer), Is.EqualTo(4_000));
                Assert.That(scene.Bank(mate), Is.EqualTo(4_001));
                Assert.That(contract.Reserved, Is.Zero);
                Assert.That(scene.Total, Is.EqualTo(10_000));
                var renamed = (HumanoidCharacterProfile) scene.Prefs.GetPreferences(client.Session.UserId).Characters[client.Slot];
                scene.Prefs.SetProfile(client.Session.UserId, client.Slot, renamed.WithName(client.Name)).Wait();
                Assert.That(scene.Book.UsesSlot(client.Session.UserId, client.Slot), Is.False);
                var expiring = scene.PostCustom(client, 1_999, WGVgPayMode.Secured);
                Assert.That(scene.Book.Accept(signer.Body, expiring), Is.Null);
                scene.Book.Get(expiring)!.Expires = TimeSpan.Zero;
                scene.Book.ExpireContracts();
                Assert.That(scene.Book.Get(expiring)!.Reserved, Is.Zero);
                Assert.That(scene.Book.CanCover(client.Holder, 1_999), Is.True);
                var shift = scene.PostCustom(client, 1_999, WGVgPayMode.Secured);
                Assert.That(scene.Book.Accept(signer.Body, shift), Is.Null);
                scene.Book.ExpireContracts(ending: true);
                Assert.That(scene.Book.Get(shift)!.Live, Is.False);
                Assert.That(scene.Book.Get(shift)!.Reserved, Is.Zero);
                Assert.That(scene.Bank(client), Is.EqualTo(1_999));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A contract is between its client and the Vipers. A bystander is sent nothing, can do nothing to it, and
    /// finds nothing on a PDA that is not theirs. The thread carries both sides and nobody else.
    /// </summary>
    [Test]
    public async Task OnlyTheClientAndTheVipersSeeAContract()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 0, true));
        var (client, viper) = (scene[0], scene[1]);
        // The bystander is the one real game client, so what reaches a client can be read on its own side.
        var third = await scene.Join(pair.Player!, "Tess Third", 100_000, viper: false, dummy: false);
        var clientSide = pair.Client.System<WGVgContractsBookSystem>();
        // The pooled client may hold a book from an earlier test, so the test watches for a new one.
        WGVgContractsBook? stale = null;
        await pair.Client.WaitPost(() => stale = clientSide.Book);
        var signed = 0;
        var open = 0;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                signed = scene.PostCustom(client, 5_000, WGVgPayMode.After, "Quiet work");
                open = scene.PostCustom(client, 5_000, WGVgPayMode.After, "More quiet work");
                scene.Act(viper, WGVgContractAction.Accept, signed);
                scene.Act(client, WGVgContractAction.View, signed);
                scene.Act(viper, WGVgContractAction.View, signed);
                scene.Act(client, WGVgContractAction.Say, signed, text: "Is it done?");
                scene.Act(viper, WGVgContractAction.Say, signed, text: new string('x', 300));
                scene.Act(viper, WGVgContractAction.Say, signed, text: "Second line inside a second.");
                // Both PDAs ask for their book, as an opened app does.
                scene.Em.EventBus.RaiseLocalEvent(client.App, new CartridgeUiReadyEvent(client.Pda));
                scene.Em.EventBus.RaiseLocalEvent(viper.App, new CartridgeUiReadyEvent(viper.Pda));

                var thread = scene.Book.Get(signed)!.Thread;
                Assert.That(thread, Has.Count.EqualTo(2), "A second line inside a second got past the limit.");
                Assert.That(thread[0].FromVipers, Is.False);
                Assert.That(thread[1].FromVipers, Is.True);
                Assert.That(thread[1].Text, Has.Length.EqualTo(WGVgContractRules.MaxMessage));

                // What each side is told.
                var clients = scene.Book.Book(client.Body, signed);
                Assert.That(clients.Mine.Select(c => c.Id), Is.EquivalentTo(new[] { signed, open }));
                Assert.That(clients.Board, Is.Empty, "A client was shown the Vipers' board.");
                Assert.That(clients.Thread, Has.Count.EqualTo(2));
                var vipers = scene.Book.Book(viper.Body, signed);
                Assert.That(vipers.Board.Select(c => c.Id), Is.EquivalentTo(new[] { signed, open }));
                Assert.That(vipers.Thread, Has.Count.EqualTo(2));
                Assert.That(vipers.IsViper, Is.True);

                var strangers = scene.Book.Book(third.Body, signed);
                Assert.That(strangers.Mine, Is.Empty);
                Assert.That(strangers.Board, Is.Empty);
                Assert.That(strangers.Betrayers, Is.Empty);
                Assert.That(strangers.Thread, Is.Empty);
                Assert.That(strangers.Choices, Is.Empty);
                Assert.That(strangers.Open, Is.Zero);
                Assert.That(strangers.Take, Is.Zero);

                // Nothing private is kept on a PDA, whose screen state every client near it is sent.
                var stored = scene.Em.GetComponent<UserInterfaceComponent>(client.Pda).States;
                Assert.That(stored.Values.OfType<WGVgContractsUiState>().Count(), Is.EqualTo(1));
                Assert.That(typeof(WGVgContractsUiState).GetFields(), Is.Empty, "The screen state on the PDA carries data.");
            });

            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
                Assert.That(clientSide.Book, Is.SameAs(stale), "A bystander's client was sent a book while standing beside two open PDAs."));

            await scene.Server.WaitAssertion(() =>
            {
                // The bystander presses every button there is, through their own PDA.
                var contract = scene.Book.Get(open)!;
                var lines = scene.Book.Get(signed)!.Thread.Count;
                scene.Act(third, WGVgContractAction.Accept, open);
                scene.Act(third, WGVgContractAction.Quote, open, 9_000);
                scene.Act(third, WGVgContractAction.Withdraw, open);
                scene.Act(third, WGVgContractAction.Cancel, signed);
                scene.Act(third, WGVgContractAction.JobDone, signed);
                scene.Act(third, WGVgContractAction.Confirm, signed);
                scene.Act(third, WGVgContractAction.Drop, signed);
                scene.Act(third, WGVgContractAction.Mark, signed);
                scene.Act(third, WGVgContractAction.Say, signed, text: "Let me in.");
                scene.Act(third, WGVgContractAction.View, signed);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Open));
                Assert.That(contract.Quote, Is.Zero);
                Assert.That(scene.Book.Get(signed)!.Status, Is.EqualTo(WGVgContractStatus.Active));
                Assert.That(scene.Book.Get(signed)!.Thread, Has.Count.EqualTo(lines), "A bystander wrote in the thread.");
                Assert.That(scene.Em.GetComponent<WGVgContractsCartridgeComponent>(third.App).Open, Is.Zero,
                    "A bystander opened a contract's page.");
                Assert.That(scene.Book.IsBetrayer(client.Holder), Is.False);

                // The same presses sent as if through the client's PDA, which the bystander does not carry.
                scene.Act(third, WGVgContractAction.Withdraw, open, through: client);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Open), "A message through another's PDA was obeyed.");
            });

            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientSide.Book, Is.Not.Null.And.Not.SameAs(stale), "The bystander's own app was sent no book.");
                Assert.That(clientSide.Book!.Mine, Is.Empty);
                Assert.That(clientSide.Book.Board, Is.Empty);
                Assert.That(clientSide.Book.Thread, Is.Empty);
                Assert.That(clientSide.Book.IsViper, Is.False);
            });

            await pair.Client.WaitPost(() => stale = clientSide.Book);
            // The client's PDA changes hands. It shows its new carrier their own book and nothing of the old one's.
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Em.System<InventorySystem>().TryUnequip(client.Body, "id", silent: true, force: true));
                Assert.That(scene.Em.System<SharedHandsSystem>().TryPickupAnyHand(third.Body, client.Pda, checkActionBlocker: false),
                    "The bystander could not pick the PDA up.");
                scene.Em.EventBus.RaiseLocalEvent(client.App, new CartridgeUiReadyEvent(client.Pda));
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientSide.Book, Is.Not.Null.And.Not.SameAs(stale));
                Assert.That(clientSide.Book!.Mine, Is.Empty);
                Assert.That(clientSide.Book.Thread, Is.Empty);
                Assert.That(clientSide.Book.Open, Is.Zero);
            });
            await scene.Server.WaitAssertion(() =>
            {
                scene.Act(third, WGVgContractAction.View, signed, through: client);
                scene.Act(third, WGVgContractAction.Withdraw, open, through: client);
                Assert.That(scene.Book.Get(open)!.Status, Is.EqualTo(WGVgContractStatus.Open), "A found PDA withdrew its old carrier's contract.");
            });

            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientSide.Book!.Mine, Is.Empty, "A found PDA showed its old carrier's contracts.");
                Assert.That(clientSide.Book.Thread, Is.Empty);
                Assert.That(clientSide.Book.Open, Is.Zero);
            });

            // The bystander's own post does reach them, so the silence above was not a broken line.
            await scene.Server.WaitAssertion(() =>
                Assert.That(scene.PostCustom(third, 2_000, WGVgPayMode.Before, "My own business"), Is.Not.Zero));
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientSide.Book!.Mine.Select(c => c.Title), Is.EqualTo(new[] { "My own business" }));
                Assert.That(clientSide.Book.Mine[0].Mine, Is.True);
            });

            // Reading a page is what marks its thread read.
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Book.Book(viper.Body).Board.Single(c => c.Id == signed).Unread, Is.False);
                scene.Act(viper, WGVgContractAction.View, 0);
                scene.Book.Get(signed)!.Thread.Add(new WGVgMessage(client.Session.UserId, client.Name, false, "One more thing.",
                    System.TimeSpan.Zero));
                Assert.That(scene.Book.Book(viper.Body).Board.Single(c => c.Id == signed).Unread, Is.True);
                scene.Act(viper, WGVgContractAction.View, signed);
                Assert.That(scene.Book.Book(viper.Body).Board.Single(c => c.Id == signed).Unread, Is.False);
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    // The three kinds that finish by themselves.

    /// <summary>The game map that is Caelestinus Central, and the one station on it.</summary>
    private const string RealCentral = "Frontier";

    private static void Kill(Scene scene, EntityUid target)
    {
        scene.Em.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
    }

    private static void Move(Scene scene, EntityUid uid, EntityUid grid, float x, float y = 0.5f)
    {
        scene.Em.System<SharedTransformSystem>().SetCoordinates(uid, new EntityCoordinates(grid, x, y));
    }

    private static WGVgTarget Target(Scene scene, int contract, string name)
    {
        return scene.Book.Get(contract)!.Targets.Single(t => t.Name == name);
    }

    /// <summary>Lets game time pass. The game looks at each ship's helm once a minute, on a clock no test sets.</summary>
    private static async Task Pass(Scene scene, double seconds)
    {
        var rate = scene.Server.ResolveDependency<IGameTiming>().TickRate;
        await scene.Pair.RunTicksSync((int) Math.Ceiling(seconds * rate));
    }

    private static void Credit(Scene scene, Party attacker, Party target)
    {
        var blunt = scene.Server.ProtoMan.Index<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
        scene.Em.System<Content.Shared.Damage.DamageableSystem>().TryChangeDamage(target.Body,
            new Content.Shared.Damage.DamageSpecifier(blunt, 1), true, origin: attacker.Body);
    }

    /// <summary>A vessel with a deed and a helm.</summary>
    private static EntityUid Ship(Scene scene, string name, float x, bool powered, out EntityUid helm)
    {
        var ship = scene.Track(CargoDeck.Create(scene.Em, scene.Map, new Vector2(x, 0f), 6));
        scene.Em.System<MetaDataSystem>().SetEntityName(ship, name);
        scene.Em.EnsureComponent<ShuttleDeedComponent>(ship);
        scene.Em.EnsureComponent<VesselComponent>(ship).VesselId = "Arribane";
        helm = scene.Em.SpawnAtPosition("ComputerShuttle", new EntityCoordinates(ship, 2.5f, 2.5f));
        Power(scene, helm, powered);
        return ship;
    }

    private static void Power(Scene scene, EntityUid machine, bool on)
    {
        var receiver = scene.Em.GetComponent<ApcPowerReceiverComponent>(machine);
        receiver.PowerDisabled = !on;
        receiver.NeedsPower = false;
    }

    /// <summary>Only the signed body counts. Unverified outcomes require explicit approval.</summary>
    [Test]
    public async Task ACullPaysAShareForEachDeath()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 0, true), ("Vik Viper", 0, true),
            ("Tia One", 0, false), ("Tom Two", 0, false), ("Tye Three", 0, false), ("Tex Four", 0, false),
            ("Tad Five", 0, false), ("Una Six", 0, false), ("Wim Seven", 0, false));
        var (client, viper, second) = (scene[0], scene[1], scene[2]);
        var (one, two, three, four) = (scene[3], scene[4], scene[5], scene[6]);
        var (five, six, seven) = (scene[7], scene[8], scene[9]);
        var far = await pair.CreateTestMap();
        var id = 0;
        var total = 0;
        EntityUid newBody = default;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                total = scene.Total;

                // What a list may hold.
                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 6_000, WGVgPayMode.After), Is.Zero, "An empty list went up.");
                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 6_000, WGVgPayMode.After,
                    "Tia One", "Tom Two", "Tye Three", "Tex Four", "Tad Five", "Una Six", "Wim Seven"), Is.Zero, "Seven targets went up.");
                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 6_000, WGVgPayMode.After, "Tia One", "tia one"), Is.Zero,
                    "The same target went on a list twice.");
                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 6_000, WGVgPayMode.After, "Nobody Atall"), Is.Zero,
                    "A name nobody carries went on a list.");
                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 6_000, WGVgPayMode.After, "Cy Client"), Is.Zero,
                    "A client put a cull on themselves.");

                // Half of 4001 before, and the other 2000 in four shares of 500.
                id = scene.PostPeople(client, WGVgContractKind.Cull, 4_001, WGVgPayMode.Half, "tia one", "Tom Two", "Tye Three", "Tex Four");
                Assert.That(id, Is.Not.Zero);
                Assert.That(scene.Book.Get(id)!.Targets.Select(t => t.Name), Is.EqualTo(new[] { "Tia One", "Tom Two", "Tye Three", "Tex Four" }));
                Assert.That(scene.Em.HasComponent<WGVgContractQuarryComponent>(one.Body), Is.False, "An unsigned contract marked its targets.");
                scene.Act(viper, WGVgContractAction.Accept, id);
                Assert.That(scene.Bank(viper), Is.EqualTo(2_001));
                foreach (var target in new[] { one, two, three, four })
                {
                    Assert.That(scene.Em.HasComponent<WGVgContractQuarryComponent>(target.Body), Is.True);
                    var told = scene.Book.Book(target.Body);
                    Assert.That(told.Mine, Is.Empty, "A target was told of the contract on them.");
                    Assert.That(told.Board, Is.Empty, "A target was told of the contract on them.");
                }

                scene.Em.EnsureComponent<Content.Shared.Damage.Components.GodmodeComponent>(two.Body);
                Credit(scene, viper, two);
                Assert.That(Target(scene, id, "Tom Two").Participated, Is.False);
                scene.Em.RemoveComponent<Content.Shared.Damage.Components.GodmodeComponent>(two.Body);

                // Both Vipers leave the map. Nobody of the Group is near any death that follows.
                Move(scene, viper.Body, far.Grid, 0.5f);
                Move(scene, second.Body, far.Grid, 1.5f);

                // The first target moves into a new body. The contract stays on the one she had at the signing.
                newBody = scene.Track(scene.Em.SpawnAtPosition("MobHuman", scene.Map.GridCoords));
                scene.Em.System<SharedMindSystem>().TransferTo(one.Mind, newBody);
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Em.HasComponent<WGVgContractQuarryComponent>(newBody), Is.False, "The contract followed its target into a new body.");
                Assert.That(scene.Em.HasComponent<WGVgContractQuarryComponent>(one.Body), Is.True, "The contract left the body its target had at the signing.");
                Kill(scene, newBody);
                Assert.That(Target(scene, id, "Tia One").State, Is.EqualTo(WGVgTargetState.Pending), "The death of a new body was paid for.");
                Kill(scene, one.Body);
                Assert.That(Target(scene, id, "Tia One").State, Is.EqualTo(WGVgTargetState.Review));
                Assert.That(scene.Bank(viper), Is.EqualTo(2_001));
                Assert.That(scene.Book.Review(client.Body, id, 0, true), Is.Null);
                Assert.That(Target(scene, id, "Tia One").State, Is.EqualTo(WGVgTargetState.Done), "A death with no Viper near was not paid for.");
                Assert.That(scene.Bank(viper), Is.EqualTo(2_501));
                Assert.That(scene.Book.Get(id)!.Status, Is.EqualTo(WGVgContractStatus.Active), "One target of four closed the contract.");

                // Two dies the way the game itself ends a life, by the life system's own call.
                Credit(scene, viper, two);
                Assert.That(scene.Em.System<WolfmedLifeSystem>().Kill(two.Body), Is.True);
                Assert.That(scene.Em.System<MobStateSystem>().IsDead(two.Body), Is.True);
                Assert.That(Target(scene, id, "Tom Two").State, Is.EqualTo(WGVgTargetState.Done), "A death the game itself declared was not paid for.");
                Assert.That(scene.Bank(viper), Is.EqualTo(3_001));

                // Three is torn apart, and never lies dead.
                Credit(scene, viper, three);
                scene.Em.System<BodySystem>().GibBody(three.Body);
                Assert.That(Target(scene, id, "Tye Three").State, Is.EqualTo(WGVgTargetState.Done), "A body torn apart was not paid for.");
                Assert.That(scene.Bank(viper), Is.EqualTo(3_501));

                // Four's body is taken out of the sector alive, as a long cryo sleep takes one. Nobody died.
                scene.Em.DeleteEntity(four.Body);
                Assert.That(Target(scene, id, "Tex Four").State, Is.EqualTo(WGVgTargetState.Gone), "A body that left the sector alive was paid for.");
                Assert.That(scene.Bank(viper), Is.EqualTo(3_501));
                Assert.That(scene.Book.Get(id)!.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Total, Is.EqualTo(total));

                // Someone already dead is no work for anyone.
                Assert.That(scene.PostPeople(client, WGVgContractKind.Cull, 2_000, WGVgPayMode.After, "Tom Two"), Is.Zero,
                    "A dead man went on a cull list.");

                // A death before the signing is not the contract's, and a cull whose targets are all dead cannot be signed.
                var unsigned = scene.PostPeople(client, WGVgContractKind.Cull, 2_000, WGVgPayMode.Before, "Una Six");
                Assert.That(unsigned, Is.Not.Zero);
                Kill(scene, six.Body);
                Assert.That(Target(scene, unsigned, "Una Six").State, Is.EqualTo(WGVgTargetState.Pending), "A death before the signing was paid for.");
                Assert.That(scene.Book.Accept(viper.Body, unsigned), Is.Not.Null, "A cull on the dead was signed.");
                Assert.That(scene.Bank(viper), Is.EqualTo(3_501));
                Assert.That(scene.Book.Withdraw(client.Body, unsigned), Is.Null);

                // One death settles every signed contract that names the dead.
                var twice = scene.PostPeople(client, WGVgContractKind.Cull, 2_000, WGVgPayMode.After, "Tad Five");
                var again = scene.PostPeople(client, WGVgContractKind.Cull, 1_000, WGVgPayMode.After, "Tad Five");
                Assert.That(scene.Book.Accept(viper.Body, twice), Is.Null);
                Assert.That(scene.Book.Accept(second.Body, again), Is.Null);
                Credit(scene, viper, five);
                Credit(scene, second, five);
                Kill(scene, five.Body);
                Assert.That(scene.Book.Get(twice)!.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Book.Get(again)!.Closed, Is.EqualTo(WGVgCloseReason.Paid), "One death did not settle both contracts on the dead.");
                Assert.That(scene.Bank(viper), Is.EqualTo(5_501));
                Assert.That(scene.Bank(second), Is.EqualTo(1_000));
                Assert.That(scene.Total, Is.EqualTo(total));

                // A client who is out of the round when a target dies owes its share.
                id = scene.PostPeople(client, WGVgContractKind.Cull, 1_500, WGVgPayMode.After, "Wim Seven");
                scene.Act(viper, WGVgContractAction.Accept, id);
            });

            await scene.Server.RemoveDummySession(client.Session);
            await pair.RunTicksSync(5);
            await scene.Server.WaitAssertion(() =>
            {
                Credit(scene, viper, seven);
                Kill(scene, seven.Body);
                var contract = scene.Book.Get(id)!;
                Assert.That(contract.Targets[0].State, Is.EqualTo(WGVgTargetState.Done));
                Assert.That(contract.Due, Is.EqualTo(1_500));
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Owed));
                Assert.That(scene.Bank(viper), Is.EqualTo(5_501), "A share was paid from the bank of a client who is not here.");
                Assert.That(scene.Book.MarkAt(contract), Is.EqualTo(contract.DueSince + WGVgContractSystem.Grace));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A rescue requires a living arrival on Central and evidence of an escort or approval.</summary>
    [Test]
    public async Task AnExtractionPaysForEachPersonWhoReachesCentralAlive()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 50_000, false), ("Vera Viper", 0, true), ("Fay Friend", 0, false), ("Hal Home", 0, false));
        var (client, viper, friend, home) = (scene[0], scene[1], scene[2], scene[3]);
        var central = await pair.CreateTestMap();
        var far = await pair.CreateTestMap();
        EntityUid ship = default;
        var id = 0;
        var total = 0;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                total = scene.Total;
                DrydockTest.SetFloor(pair, central.Grid, 8);

                // The grid components the real map gives Central, put on a grid the way the station system puts them.
                var station = scene.Server.ProtoMan.Index<GameMapPrototype>(RealCentral).Stations[RealCentral];
                Assert.That(station.gridComponents.TryGetValue("WGTradeStation", out var role), Is.True,
                    "The real Central's grid carries no trade station id.");
                ((EntityManager) scene.Em).AddComponent(central.Grid, role!, true);
                Assert.That(scene.Em.GetComponent<WGTradeStationComponent>(central.Grid).Id, Is.EqualTo(WGVgContractSystem.Central),
                    "The real Central carries another id than the one an extraction looks for.");

                // A ship lies docked at Central.
                ship = scene.Track(CargoDeck.Create(scene.Em, central, new Vector2(20f, 0f), 6));
                CargoDeck.Dock(scene.Em, CargoDeck.AddPort(scene.Em, central.Grid, new Vector2(7.5f, 2.5f), 90f),
                    CargoDeck.AddPort(scene.Em, ship, new Vector2(0.5f, 2.5f), -90f));
                Assert.That(scene.Em.System<DockingSystem>().GetDocks(ship).Any(dock => dock.Comp.Docked), Is.True, "The ship did not dock.");

                Move(scene, home.Body, central.Grid, 0.5f);
                Assert.That(scene.Book.OnCentral(home.Body), Is.True);
                Assert.That(scene.Book.OnCentral(friend.Body), Is.False);

                // Nobody is rescued from the place they are to be brought to.
                var pointless = scene.PostPeople(client, WGVgContractKind.Extraction, 2_000, WGVgPayMode.Before, "Hal Home");
                Assert.That(scene.Book.Accept(viper.Body, pointless), Is.Not.Null, "A rescue of someone already on Central was signed.");
                Assert.That(scene.Total, Is.EqualTo(total));
                Assert.That(scene.Book.Withdraw(client.Body, pointless), Is.Null);

                // The client lists themselves and two others. 3000 when done, in three shares.
                id = scene.PostPeople(client, WGVgContractKind.Extraction, 3_000, WGVgPayMode.After, "Cy Client", "Fay Friend", "Hal Home");
                Assert.That(id, Is.Not.Zero, "A client could not ask for their own rescue.");
                Assert.That(scene.Book.Accept(viper.Body, id), Is.Null);

                // The Viper who signed goes far away. Nobody of the Group is near anyone from here on.
                Move(scene, viper.Body, far.Grid, 0.5f);
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(Target(scene, id, "Cy Client").Away, Is.True);
                Assert.That(Target(scene, id, "Fay Friend").Away, Is.True);
                Assert.That(Target(scene, id, "Hal Home").Away, Is.False);

                // The friend comes aboard the ship that lies docked at Central.
                Move(scene, friend.Body, ship, 2.5f, 2.5f);
                Assert.That(scene.Book.OnCentral(friend.Body), Is.False, "A ship docked at Central read as Central.");
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(Target(scene, id, "Hal Home").State, Is.EqualTo(WGVgTargetState.Pending), "Someone who never left Central was rescued.");
                Assert.That(Target(scene, id, "Fay Friend").State, Is.EqualTo(WGVgTargetState.Pending), "Someone aboard a ship docked at Central was paid for.");
                Assert.That(scene.Bank(viper), Is.Zero);

                // The friend steps onto Central alone, and the client is carried in dead.
                Move(scene, friend.Body, central.Grid, 6.5f, 6.5f);
                Move(scene, viper.Body, central.Grid, 6.5f, 6.5f);
                Kill(scene, client.Body);
                Move(scene, client.Body, central.Grid, 1.5f, 1.5f);
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(Target(scene, id, "Fay Friend").State, Is.EqualTo(WGVgTargetState.Review));
                Assert.That(scene.Bank(viper), Is.Zero);
                Assert.That(scene.Book.Review(client.Body, id, 1, true), Is.Null);
                Move(scene, viper.Body, central.Grid, 1.5f, 2.5f);
                Assert.That(scene.Bank(viper), Is.EqualTo(1_000));
                Assert.That(Target(scene, id, "Cy Client").State, Is.EqualTo(WGVgTargetState.Pending), "A body brought in dead was paid for.");

                // Revived on Central, the client counts.
                scene.Em.System<MobStateSystem>().ChangeMobState(client.Body, MobState.Alive);
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(Target(scene, id, "Cy Client").State, Is.EqualTo(WGVgTargetState.Done));
                Assert.That(scene.Bank(viper), Is.EqualTo(2_000));
                Assert.That(scene.Book.Get(id)!.Status, Is.EqualTo(WGVgContractStatus.Active));
                Assert.That(scene.Total, Is.EqualTo(total));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Ship sales, unverified losses and crew involvement have different payment rules.</summary>
    [Test]
    public async Task AHullPaysForEachShipDestroyedOrLeftAWreck()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 0, true));
        var (client, viper) = (scene[0], scene[1]);
        var hidden = (await pair.CreateTestMap()).Grid.Owner;
        var fresh = (await pair.CreateTestMap()).Grid.Owner;
        var stranger = (await pair.CreateTestMap()).Grid.Owner;
        EntityUid destroyed = default, sold = default, wrecked = default, cold = default, early = default, traded = default, tug = default;
        EntityUid helm = default, port = default;
        var id = 0;
        var waiting = 0;
        var listed = 0;
        var total = 0;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                total = scene.Total;
                destroyed = Ship(scene, "Albatross", 40f, true, out _);
                sold = Ship(scene, "Bittern", 60f, true, out _);
                wrecked = Ship(scene, "Curlew", 80f, true, out helm);
                cold = Ship(scene, "Dunlin", 100f, false, out _);
                early = Ship(scene, "Gannet", 120f, true, out _);
                traded = Ship(scene, "Heron", 140f, true, out _);
                tug = scene.Track(CargoDeck.Create(scene.Em, scene.Map, new Vector2(160f, 0f), 6));
                scene.Em.System<MetaDataSystem>().SetEntityName(hidden, "Egret");
                scene.Em.System<MetaDataSystem>().SetEntityName(fresh, "Fulmar");
                scene.Em.EnsureComponent<ShuttleDeedComponent>(hidden);
                scene.Em.EnsureComponent<ShuttleDeedComponent>(fresh);
                scene.Em.EnsureComponent<IFFComponent>(hidden);
                scene.Em.System<SharedShuttleSystem>().AddIFFFlag(hidden, IFFFlags.HideLabel);
                scene.Em.EnsureComponent<WGNewbieShipComponent>(fresh);

                Assert.That(scene.Book.Listed(destroyed), Is.True);
                Assert.That(scene.Book.Listed(hidden), Is.False);
                Assert.That(scene.Book.Listed(stranger), Is.False);
                var choices = scene.Book.DeliveredBook(client.Body, 0, WGVgContractKind.Hull).Choices;
                Assert.That(choices, Does.Contain("Albatross").And.Not.Contain("Egret").And.Not.Contain("Fulmar"));
                scene.Em.System<MetaDataSystem>().SetEntityName(sold, "ALBATROSS");
                Assert.That(scene.Book.DeliveredBook(client.Body, 0, WGVgContractKind.Hull).Choices,
                    Does.Not.Contain("Albatross").And.Not.Contain("ALBATROSS"));
                scene.Em.System<MetaDataSystem>().SetEntityName(sold, "Bittern");
                scene.Em.System<SharedShuttleSystem>().AddIFFFlag(sold, IFFFlags.HideLabelAlways);
                Assert.That(scene.Book.DeliveredBook(client.Body, 0, WGVgContractKind.Hull).Choices, Does.Not.Contain("Bittern"));
                scene.Em.System<SharedShuttleSystem>().RemoveIFFFlag(sold, IFFFlags.HideLabelAlways);

                Assert.That(scene.PostShips(client, 4_000, WGVgPayMode.After, hidden), Is.Zero, "A ship running dark went on a list.");
                Assert.That(scene.PostShips(client, 4_000, WGVgPayMode.After, fresh), Is.Zero, "A new player's ship went on a list.");
                Assert.That(scene.PostShips(client, 4_000, WGVgPayMode.After, destroyed, destroyed), Is.Zero, "A ship went on a list twice.");
                Assert.That(scene.PostShips(client, 4_000, WGVgPayMode.After, stranger), Is.Zero, "A grid that is no ship went on a list.");
            });

            // The game looks at each ship's helm once a minute.
            await Pass(scene, 65);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Em.TryGetComponent<ShipActivityComponent>(wrecked, out var live), Is.True, "The game does not watch a ship's helm.");
                Assert.That(live!.InactiveLastCheck, Is.False, "A ship with a powered helm read as dark.");
                Assert.That(scene.Em.GetComponent<ShipActivityComponent>(cold).InactiveLastCheck, Is.True, "A ship with a dead helm read as live.");

                // Four ships, 4000 when done, 1000 a hull.
                id = scene.PostShips(client, 4_000, WGVgPayMode.After, destroyed, sold, wrecked, cold);
                Assert.That(id, Is.Not.Zero);
                Assert.That(scene.Book.Accept(viper.Body, id), Is.Null);

                Assert.That(Target(scene, id, "Curlew").SeenActive, Is.False, "A reading from before signing counted.");

                // Two contracts nobody has signed. One ship is gone before anyone does.
                waiting = scene.PostShips(client, 2_000, WGVgPayMode.Before, early);
                listed = scene.PostShips(client, 2_000, WGVgPayMode.Before, traded);
                Assert.That(waiting, Is.Not.Zero);
                Assert.That(listed, Is.Not.Zero);
                scene.Em.DeleteEntity(early);
            });

            await Pass(scene, 65);
            await scene.Server.WaitAssertion(() =>
            {
                foreach (var ship in new[] { destroyed, sold, wrecked, cold })
                {
                    Assert.That(scene.Em.HasComponent<WGVgContractHullComponent>(ship), Is.True);
                }

                Assert.That(Target(scene, id, "Curlew").SeenActive, Is.True);
                Assert.That(Target(scene, id, "Dunlin").SeenActive, Is.False, "A helm that was dark at the signing counted as having had power.");
                Assert.That(scene.Book.Get(waiting)!.Closed, Is.EqualTo(WGVgCloseReason.Gone), "A ship lost before the signing was paid for.");
                Assert.That(scene.Total, Is.EqualTo(total));
                Assert.That(scene.Bank(viper), Is.Zero);

                scene.Em.DeleteEntity(destroyed);
                Assert.That(Target(scene, id, "Albatross").State, Is.EqualTo(WGVgTargetState.Review));
                Assert.That(scene.Bank(viper), Is.Zero);
                Assert.That(scene.Book.Review(viper.Body, id, 0, true), Is.Not.Null);
                Assert.That(scene.Book.Review(client.Body, id, 0, true), Is.Null);
                Assert.That(scene.Book.Review(client.Body, id, 0, true), Is.Not.Null);
                var hit = new Content.Server._WG.NpcCrew.WGCrewHullHitEvent(wrecked, scene.Map.Grid);
                scene.Em.EventBus.RaiseEvent(EventSource.Local, ref hit);
                Assert.That(scene.Bank(viper), Is.EqualTo(1_000));

                // Sold at the shipyard, which announces the sale and then takes the hull apart over the ticks that follow.
                var sale = new ShipSoldEvent(sold, EntityUid.Invalid, EntityUid.Invalid, 0);
                scene.Em.EventBus.RaiseEvent(EventSource.Local, ref sale);
                Assert.That(Target(scene, id, "Bittern").State, Is.EqualTo(WGVgTargetState.Gone), "A sold ship stayed on the list.");
                scene.Em.System<WGHullRetireSystem>().Retire(sold);

                // The same sale, of a ship on a contract nobody has signed.
                var trade = new ShipSoldEvent(traded, EntityUid.Invalid, EntityUid.Invalid, 0);
                scene.Em.EventBus.RaiseEvent(EventSource.Local, ref trade);
                Assert.That(scene.Book.Get(listed)!.Closed, Is.EqualTo(WGVgCloseReason.Gone), "A sold ship stayed on an unsigned contract.");
                Assert.That(scene.Book.Accept(viper.Body, listed), Is.Not.Null, "A contract on a sold ship was signed.");

                var other = Ship(scene, "Kestrel", 180f, true, out _);
                var partial = scene.PostShips(client, 2000, WGVgPayMode.After, wrecked, other);
                Assert.That(scene.Book.Quote(viper.Body, partial, 3000), Is.Null);
                var partialOffer = scene.Book.Get(partial)!;
                var revision = partialOffer.Revision;
                var pending = scene.PostShips(client, 1000, WGVgPayMode.Secured, other);
                Assert.That(scene.Book.Accept(viper.Body, pending), Is.Null);
                var reviewed = scene.Book.Get(pending)!;
                reviewed.Targets.Single().State = WGVgTargetState.Review;
                var partialSale = new ShipSoldEvent(other, EntityUid.Invalid, EntityUid.Invalid, 0);
                scene.Em.EventBus.RaiseEvent(EventSource.Local, ref partialSale);
                Assert.That(reviewed.Closed, Is.EqualTo(WGVgCloseReason.Gone));
                Assert.That(reviewed.Reserved, Is.Zero);
                Assert.That(scene.Book.Review(client.Body, pending, 0, true), Is.Not.Null);
                Assert.That(partialOffer.Revision, Is.GreaterThan(revision));
                Assert.That(partialOffer.Quote, Is.Zero);
                Assert.That(partialOffer.Targets.Single().Ship, Is.EqualTo(wrecked));
                Assert.That(scene.Book.Accept(viper.Body, partial), Is.Null);
                Assert.That(scene.Book.Drop(viper.Body, partial), Is.Null);
                Assert.That(scene.Book.Withdraw(client.Body, partial), Is.Null);

                // The third ship's helm loses its power.
                Power(scene, helm, false);
            });

            await Pass(scene, 65);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Em.EntityExists(sold), Is.False, "The yard did not take the sold hull apart.");
                Assert.That(Target(scene, id, "Bittern").State, Is.EqualTo(WGVgTargetState.Gone));
                Assert.That(scene.Bank(viper), Is.EqualTo(1_000), "A sold ship was paid for when the yard took it apart.");

                Assert.That(scene.Em.GetComponent<ShipActivityComponent>(wrecked).InactiveLastCheck, Is.True, "The game did not find the dead helm.");
                var target = Target(scene, id, "Curlew");
                Assert.That(target.DarkSince, Is.Not.Null, "A helm the game found dark did not start the wreck time.");
                Assert.That(target.State, Is.EqualTo(WGVgTargetState.Pending), "A ship counted as a wreck the moment its helm went dark.");

                // It ties up at a tug with the wreck time run out. Time in dock is no time adrift.
                port = CargoDeck.AddPort(scene.Em, wrecked, new Vector2(5.5f, 2.5f), 90f);
                CargoDeck.Dock(scene.Em, port, CargoDeck.AddPort(scene.Em, tug, new Vector2(0.5f, 2.5f), -90f));
                Assert.That(target.DarkSince, Is.Null, "Docking must reset the timer before the next poll.");
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                var target = Target(scene, id, "Curlew");
                Assert.That(target.State, Is.EqualTo(WGVgTargetState.Pending), "A wreck lying in dock was paid for.");
                Assert.That(target.DarkSince, Is.Null, "Time in dock counted as time adrift.");
                scene.Em.System<DockingSystem>().Undock((port, scene.Em.GetComponent<DockingComponent>(port)));
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                var target = Target(scene, id, "Curlew");
                Assert.That(target.DarkSince, Is.Not.Null, "A dark ship that cast off did not start the wreck time.");
                Assert.That(target.State, Is.EqualTo(WGVgTargetState.Pending));

                // It has lain adrift a minute short of two hours.
                target.DarkSince -= TimeSpan.FromMinutes(119);
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                var target = Target(scene, id, "Curlew");
                Assert.That(target.State, Is.EqualTo(WGVgTargetState.Pending), "A ship adrift for less than two hours was paid for as a wreck.");

                // Now the two hours are up. They are up as well for the ship that was dark before anyone signed.
                target.DarkSince -= TimeSpan.FromMinutes(2);
                var never = Target(scene, id, "Dunlin");
                Assert.That(never.DarkSince, Is.Not.Null);
                never.DarkSince -= WGVgContractSystem.WreckTime;
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(Target(scene, id, "Curlew").State, Is.EqualTo(WGVgTargetState.Done), "A ship adrift and dark for two hours was not paid for.");
                Assert.That(Target(scene, id, "Dunlin").State, Is.EqualTo(WGVgTargetState.Pending), "A ship that was dark at the signing was paid for as a wreck.");
                Assert.That(scene.Bank(viper), Is.EqualTo(2_000));
                Assert.That(scene.Bank(client), Is.EqualTo(98_000));
                Assert.That(scene.Book.Get(id)!.Status, Is.EqualTo(WGVgContractStatus.Active));
                Assert.That(scene.Total, Is.EqualTo(total));
                Assert.That(scene.Em.EntityExists(wrecked), Is.True);
            });

            await pair.RunTicksSync(45);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Em.HasComponent<WGVgContractHullComponent>(wrecked), Is.False, "A finished target left its mark on a ship.");
                Assert.That(scene.Em.HasComponent<WGVgContractHullComponent>(cold), Is.True);
            });
        }
        finally
        {
            await scene.End();
            await scene.Server.WaitPost(() =>
            {
                foreach (var ship in new[] { hidden, fresh, stranger })
                {
                    if (scene.Em.EntityExists(ship))
                        scene.Em.DeleteEntity(ship);
                }
            });
        }

        await pair.CleanReturnAsync();
    }

    // Unpaid work: the mark, a cancelled contract, and money that cannot move.

    /// <summary>
    /// A client who leaves finished work unpaid can be marked once the grace time is over. The Vipers hear it on
    /// their own channel, the marked client can post nothing, and paying the debt lifts the mark.
    /// </summary>
    [Test]
    public async Task AnUnpaidClientIsMarkedAndPayingLiftsTheMark()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 20_000, false), ("Vera Viper", 0, true), ("Vic Viper", 0, true));
        var (client, viper, second) = (scene[0], scene[1], scene[2]);
        var probe = scene.Em.System<WGRadioOnJoinProbeSystem>();
        var id = 0;
        var total = 0;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                probe.Heard.Clear();
                var receiver = scene.Track(scene.Em.SpawnAtPosition(null, scene.Map.GridCoords));
                scene.Em.EnsureComponent<ActiveRadioComponent>(receiver).Channels.Add(WGVgContractSystem.ViperChannel);
                scene.Em.EnsureComponent<WGRadioOnJoinProbeComponent>(receiver);

                total = scene.Total;
                id = scene.PostCustom(client, 5_000, WGVgPayMode.After);
                var contract = scene.Book.Get(id)!;
                scene.Act(viper, WGVgContractAction.Accept, id);
                Assert.That(scene.Book.MarkAt(contract), Is.Null, "A client could be marked before any work was done.");
                Assert.That(scene.Book.Mark(viper.Body, id), Is.Not.Null);
                scene.Act(viper, WGVgContractAction.JobDone, id);

                contract.JobDoneAt -= WGVgContractSystem.Grace;
                Assert.That(scene.Book.MarkAt(contract), Is.Null);
                Assert.That(scene.Book.Mark(viper.Body, id), Is.Not.Null);
                Assert.That(scene.Book.Collect(viper.Body, id), Is.Not.Null);
                scene.SetBank(client, 0);
                Assert.That(scene.Book.Confirm(client.Body, id), Is.Not.Null);
                scene.SetBank(client, total);
                Assert.That(scene.Book.Mark(viper.Body, id), Is.Not.Null);
                contract.DueSince -= WGVgContractSystem.Grace;
                Assert.That(scene.Book.Mark(second.Body, id), Is.Null);
                Assert.That(scene.Book.IsBetrayer(client.Holder), Is.True);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Owed));
                Assert.That(contract.Due, Is.EqualTo(5_000));
                Assert.That(scene.Em.HasComponent<WGVgBetrayerComponent>(client.Body), Is.True);
                Assert.That(scene.Total, Is.EqualTo(total), "A mark moved money.");

                // Marked once, however often it is pressed.
                Assert.That(scene.Book.Mark(viper.Body, id), Is.Not.Null);

                var board = scene.Book.Book(viper.Body);
                Assert.That(board.Betrayers.Select(b => (b.Name, b.Debt, b.Contract)), Is.EqualTo(new[] { ("Cy Client", 5_000, id) }));
                Assert.That(scene.Book.Book(client.Body).Betrayers, Is.Empty, "A client was shown the betrayer list.");
                Assert.That(scene.Book.Book(client.Body).Betrayer, Is.True);
                Assert.That(scene.PostCustom(client, 1_000, WGVgPayMode.Before), Is.Zero, "A betrayer posted a new contract.");
            });

            await pair.RunTicksSync(5);
            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(probe.Heard, Has.Count.EqualTo(1), "The Viper channel heard the mark other than once.");
                Assert.That(probe.Heard[0], Does.Contain("Cy Client").And.Contain("5000"));

                // The client pays. The money is the signer's, not that of the Viper who pressed the mark.
                scene.Act(second, WGVgContractAction.Pay, id);
                Assert.That(scene.Book.Get(id)!.Due, Is.EqualTo(5_000), "A Viper paid a client's debt for them.");
                scene.Act(client, WGVgContractAction.Pay, id);
                var contract = scene.Book.Get(id)!;
                Assert.That(contract.Due, Is.Zero);
                Assert.That(contract.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Bank(viper), Is.EqualTo(5_000));
                Assert.That(scene.Bank(second), Is.Zero);
                Assert.That(scene.Book.IsBetrayer(client.Holder), Is.False, "Paying the debt did not lift the mark.");
                Assert.That(scene.Total, Is.EqualTo(total));
                Assert.That(scene.PostCustom(client, 1_000, WGVgPayMode.Before), Is.Not.Zero, "A cleared client could not post.");
            });

            await pair.RunTicksSync(40);
            await scene.Server.WaitAssertion(() =>
                Assert.That(scene.Em.HasComponent<WGVgBetrayerComponent>(client.Body), Is.False, "The mark stayed on a cleared body."));
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Only confirmed work can become collectible. Only officers may waive it.</summary>
    [Test]
    public async Task DisputesRequireApprovalAndWaiversRequireRank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 20_000, false), ("Vera Viper", 0, true));
        var (client, viper) = (scene[0], scene[1]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var total = scene.Total;

                // Cancelled while the work is under way: closed, the part paid before kept, nothing owed.
                var early = scene.PostCustom(client, 3_000, WGVgPayMode.Before);
                scene.Act(viper, WGVgContractAction.Accept, early);
                scene.Act(viper, WGVgContractAction.Cancel, early);
                Assert.That(scene.Book.Get(early)!.Live, Is.True, "A Viper cancelled a client's contract.");
                scene.Act(client, WGVgContractAction.Cancel, early);
                var first = scene.Book.Get(early)!;
                Assert.That(first.Closed, Is.EqualTo(WGVgCloseReason.Cancelled));
                Assert.That(first.Due, Is.Zero);
                Assert.That(scene.Book.MarkAt(first), Is.Null);
                Assert.That(scene.Bank(viper), Is.EqualTo(3_000));

                // Disputing a report cannot authorize a withdrawal.
                var late = scene.PostCustom(client, 4_001, WGVgPayMode.Half);
                scene.Act(viper, WGVgContractAction.Accept, late);
                scene.Act(viper, WGVgContractAction.JobDone, late);
                scene.Act(client, WGVgContractAction.Cancel, late);
                var second = scene.Book.Get(late)!;
                Assert.That(second.Status, Is.EqualTo(WGVgContractStatus.Disputed));
                Assert.That(second.Due, Is.Zero);
                Assert.That(scene.Book.Mark(viper.Body, late), Is.Not.Null);
                Assert.That(scene.Book.Collect(viper.Body, late), Is.Not.Null);
                var balance = scene.Bank(client);
                scene.SetBank(client, 0);
                Assert.That(scene.Book.Confirm(client.Body, late), Is.Not.Null);
                scene.SetBank(client, balance);
                second.DueSince -= WGVgContractSystem.Grace;
                Assert.That(scene.Book.Mark(viper.Body, late), Is.Null);
                Assert.That(scene.Book.IsBetrayer(client.Holder), Is.True);

                // The Vipers forgive it: nothing more is owed and the mark is off.
                Assert.That(scene.Book.Pardon(client.Body, late), Is.Not.Null, "A client pardoned themselves.");
                Assert.That(scene.Book.Pardon(viper.Body, late), Is.Not.Null);
                var roles = scene.Em.System<SharedRoleSystem>();
                roles.MindRemoveRole<JobRoleComponent>(viper.Mind);
                roles.MindAddJobRole(viper.Mind, silent: true, jobPrototype: "VGCommander");
                Assert.That(scene.Book.Pardon(viper.Body, late), Is.Null);
                Assert.That(second.Due, Is.Zero);
                Assert.That(second.Closed, Is.EqualTo(WGVgCloseReason.Pardoned));
                Assert.That(scene.Book.IsBetrayer(client.Holder), Is.False);
                Assert.That(scene.Bank(viper), Is.EqualTo(3_000 + 2_001), "A pardon moved money.");
                Assert.That(scene.Total, Is.EqualTo(total));

                var rescue = scene.PostPeople(client, WGVgContractKind.Extraction, 2_000, WGVgPayMode.After, "Cy Client");
                Assert.That(rescue, Is.Not.Zero);
                Assert.That(scene.Book.Accept(viper.Body, rescue), Is.Null);
                Assert.That(scene.Book.Get(rescue)!.Status, Is.EqualTo(WGVgContractStatus.Active));
                Assert.That(scene.Book.Cancel(client.Body, rescue), Is.Not.Null);
                Assert.That(scene.Book.Withdraw(client.Body, rescue), Is.Not.Null);
                Assert.That(scene.Book.Get(rescue)!.Status, Is.EqualTo(WGVgContractStatus.Active));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Money that cannot move when it falls due is owed, never lost. It is paid or collected later, to the signer,
    /// or with the signer out of the round to a Viper who is in it.
    /// </summary>
    [Test]
    public async Task MoneyThatCannotMoveIsOwedAndNeverLost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 20_000, false), ("Vera Viper", 0, true), ("Vic Viper", 0, true));
        var (client, viper, second) = (scene[0], scene[1], scene[2]);
        var deposits = true;
        var gone = 0;
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                deposits = scene.Server.CfgMan.GetCVar(MonoCVars.DepositEnabled);
                var total = scene.Total;

                // The client confirms with an empty bank: the rest is owed from the moment of the report.
                var id = scene.PostCustom(client, 6_000, WGVgPayMode.After);
                var contract = scene.Book.Get(id)!;
                scene.Act(viper, WGVgContractAction.Accept, id);
                scene.Act(viper, WGVgContractAction.JobDone, id);
                scene.SetBank(client, 100);
                Assert.That(scene.Book.Confirm(client.Body, id), Is.Not.Null);
                Assert.That(contract.Status, Is.EqualTo(WGVgContractStatus.Owed));
                Assert.That(contract.Due, Is.EqualTo(6_000));
                Assert.That(contract.DueSince, Is.Not.Null);
                Assert.That(scene.Bank(client), Is.EqualTo(100));
                Assert.That(scene.Bank(viper), Is.Zero);
                scene.SetBank(client, 20_000);

                // With deposits switched off nothing can be received, so nothing is taken either.
                scene.Server.CfgMan.SetCVar(MonoCVars.DepositEnabled, false);
                Assert.That(scene.Book.Pay(client.Body, id), Is.Not.Null);
                Assert.That(scene.Book.Collect(second.Body, id), Is.Not.Null);
                Assert.That(scene.Bank(client), Is.EqualTo(20_000), "Money was taken that could not be delivered.");
                Assert.That(contract.Due, Is.EqualTo(6_000));
                scene.Server.CfgMan.SetCVar(MonoCVars.DepositEnabled, true);

                scene.SetBank(viper, int.MaxValue - 1);
                Assert.That(scene.Book.Pay(client.Body, id), Is.Not.Null);
                Assert.That(scene.Bank(client), Is.EqualTo(20_000));
                Assert.That(scene.Bank(viper), Is.EqualTo(int.MaxValue - 1));
                Assert.That(contract.Due, Is.EqualTo(6_000));
                scene.SetBank(viper, 0);

                // Another Viper collects. It is the signer who is paid.
                Assert.That(scene.Book.Collect(client.Body, id), Is.Not.Null, "A client collected their own debt.");
                Assert.That(scene.Book.Collect(second.Body, id), Is.Null);
                Assert.That(scene.Bank(viper), Is.EqualTo(6_000));
                Assert.That(scene.Bank(second), Is.Zero, "The collecting Viper was paid instead of the signer.");
                Assert.That(contract.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Total, Is.EqualTo(total));

                // A signer who cannot give the before-share back keeps the contract.
                var kept = scene.PostCustom(client, 2_000, WGVgPayMode.Before);
                scene.Act(viper, WGVgContractAction.Accept, kept);
                scene.SetBank(viper, 0);
                Assert.That(scene.Book.Drop(viper.Body, kept), Is.Not.Null, "A drop went through unrepaid.");
                Assert.That(scene.Book.Get(kept)!.Signer, Is.EqualTo(viper.Holder));
                Assert.That(scene.Book.Get(kept)!.Status, Is.EqualTo(WGVgContractStatus.Active));
                scene.SetBank(viper, 8_000);

                // With the money in hand the drop repays the client and puts the contract back on the book.
                Assert.That(scene.Book.Drop(second.Body, kept), Is.Not.Null, "A Viper dropped another's contract.");
                var clientBefore = scene.Bank(client);
                Assert.That(scene.Book.Drop(viper.Body, kept), Is.Null);
                Assert.That(scene.Bank(client), Is.EqualTo(clientBefore + 2_000));
                Assert.That(scene.Bank(viper), Is.EqualTo(6_000));
                Assert.That(scene.Book.Get(kept)!.Status, Is.EqualTo(WGVgContractStatus.Open));
                Assert.That(scene.Book.Get(kept)!.Signer, Is.Null);
                Assert.That(scene.Book.Get(kept)!.Paid, Is.Zero);
                Assert.That(scene.Book.Withdraw(client.Body, kept), Is.Null);

                // The signer leaves the round before the client confirms.
                gone = scene.PostCustom(client, 2_500, WGVgPayMode.After);
                scene.Act(viper, WGVgContractAction.Accept, gone);
                scene.Act(viper, WGVgContractAction.JobDone, gone);
            });

            await scene.Server.RemoveDummySession(viper.Session);
            await pair.RunTicksSync(5);

            await scene.Server.WaitAssertion(() =>
            {
                var before = scene.Bank(client);
                scene.Book.Confirm(client.Body, gone);
                Assert.That(scene.Bank(second), Is.Zero, "A non-signer took an offline signer's payment.");
                var contract = scene.Book.Get(gone)!;
                Assert.That(scene.Bank(client) + contract.Paid, Is.EqualTo(before));
                Assert.That(contract.Paid + contract.Due, Is.EqualTo(2_500));
            });
        }
        finally
        {
            await scene.Server.WaitPost(() => scene.Server.CfgMan.SetCVar(MonoCVars.DepositEnabled, deposits));
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    // The PDA pages, drawn and pressed on a real game client.

    private static readonly FieldInfo PressedField =
        typeof(BaseButton).GetField("OnPressed", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static IEnumerable<Control> Tree(Control root) => WGWeaponListChecks.Tree(root);

    /// <summary>The one button on screen that reads as the given string does.</summary>
    private static VgButton Button(Control root, string key, params (string, object)[] args)
    {
        var text = Loc.GetString(key, args);
        var found = Tree(root).OfType<VgButton>().Where(b => b.VisibleInTree && b.Text == text).ToList();
        Assert.That(found, Has.Count.EqualTo(1), $"Expected one button on screen reading \"{text}\".");
        return found[0];
    }

    /// <summary>The one text field on screen with the given hint.</summary>
    private static LineEdit Edit(Control root, string key)
    {
        var hint = Loc.GetString(key);
        var found = Tree(root).OfType<LineEdit>().Where(e => e.VisibleInTree && e.PlaceHolder == hint).ToList();
        Assert.That(found, Has.Count.EqualTo(1), $"Expected one field on screen hinting \"{hint}\".");
        return found[0];
    }

    private static List<VgContractRow> Rows(Control root)
    {
        return Tree(root).OfType<VgContractRow>().Where(r => r.VisibleInTree).ToList();
    }

    private static List<string> Labels(Control root)
    {
        return Tree(root).OfType<Label>().Where(l => l.VisibleInTree && l.Text != null).Select(l => l.Text!).ToList();
    }

    /// <summary>How many wrapped lines on screen carry the given words.</summary>
    private static int Said(Control root, string words)
    {
        return Tree(root).OfType<RichTextLabel>().Count(l => l.VisibleInTree && (l.GetMessage() ?? string.Empty).Contains(words));
    }

    /// <summary>Every line of text that is not cut on purpose has the room it needs, inside the page.</summary>
    private static void AssertTextFits(Control root, string when)
    {
        var edge = root.GlobalPosition.X + root.Size.X;
        Assert.That(root.Size.X, Is.GreaterThan(100), "The page was never laid out.");
        var top = root;
        while (top.Parent != null)
        {
            top = top.Parent;
        }

        foreach (var label in Tree(root).OfType<Label>().ToList())
        {
            if (!label.VisibleInTree || label.ClipText || string.IsNullOrEmpty(label.Text))
                continue;

            // The same words measured afresh, at the screen's own scale.
            var alone = new Label { Text = label.Text, FontOverride = label.FontOverride };
            top.AddChild(alone);
            alone.Measure(new Vector2(4000, 400));
            top.RemoveChild(alone);
            Assert.That(label.Size.X + 0.5f, Is.GreaterThanOrEqualTo(alone.DesiredSize.X),
                $"{when}: \"{label.Text}\" needs {alone.DesiredSize.X} and has {label.Size.X}.");
            Assert.That(label.GlobalPosition.X + alone.DesiredSize.X, Is.LessThanOrEqualTo(edge + 0.5f),
                $"{when}: \"{label.Text}\" runs off the page.");
        }
    }

    /// <summary>A click on the middle of any button on screen lands on that button and on nothing laid over it.</summary>
    private static void AssertButtonsTakeClicks(IUserInterfaceManager ui, Control root, string when)
    {
        var tried = 0;
        foreach (var button in Tree(root).OfType<BaseButton>())
        {
            if (!button.VisibleInTree || button.Window is not { } window)
                continue;

            // A button scrolled out of its page is not there to be clicked.
            var middle = button.GlobalPixelPosition + button.PixelSize / 2;
            var inView = true;
            for (var above = button.Parent; above != null && inView; above = above.Parent)
            {
                inView = !above.RectClipContent || above.GlobalPixelRect.Contains(middle);
            }

            if (!inView)
                continue;

            var hit = ui.MouseGetControl(new ScreenCoordinates(middle, window.Id));
            var name = button is VgButton named ? named.Text : button.GetType().Name;
            Assert.That(hit, Is.SameAs(button), $"{when}: a click on \"{name}\" lands on {hit}.");
            tried++;
        }

        Assert.That(tried, Is.GreaterThan(0), $"{when}: no button was on screen to be clicked.");
    }


    /// <summary>The scroll bar of the page on screen, shown or not.</summary>
    private static VScrollBar PageBar(Control root)
    {
        var scroll = Tree(root).OfType<ScrollContainer>().Single(s => s.VisibleInTree);
        return scroll.Children.OfType<VScrollBar>().Single();
    }

    /// <summary>Presses a button as a click does, and refuses one a player could not press.</summary>
    private static void Press(BaseButton button)
    {
        Assert.That(button.VisibleInTree, Is.True, "A hidden button was pressed.");
        Assert.That(button.Disabled, Is.False, "A disabled button was pressed.");
        (PressedField.GetValue(button) as Action<BaseButton.ButtonEventArgs>)?.Invoke(new BaseButton.ButtonEventArgs(button, null!));
    }

    /// <summary>
    /// The PDA pages on a real game client: a client fills the form, agrees to the Vipers' price, writes in the
    /// thread and confirms the job, each by pressing what the page shows. The same pages then draw a Viper's book.
    /// Each page is laid out in the PDA's smallest window. No button or label that is not cut on purpose may be
    /// squeezed or run off the edge, and a click on the middle of each button must land on that button.
    /// </summary>
    [Test]
    public async Task ThePagesDrawTheBookAndSendWhatIsPressed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var scene = await Scene.Start(pair, ("Vera Viper", 0, true), ("Holt Hauler", 0, false), ("Tess Tug", 0, false));
        var viper = scene[0];
        var cy = await scene.Join(pair.Player!, "Cy Client", 100_000, viper: false, dummy: false);
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var sent = new List<CartridgeMessageEvent>();
        VgContractsFragment fragment = default!;
        BoxContainer frame = default!;
        var id = 0;
        var waiting = 0;
        var reported = 0;

        // What the pages sent goes to the server as the PDA sends it, and the book comes back over the wire.
        async Task Relay()
        {
            var batch = new List<CartridgeMessageEvent>();
            await client.WaitPost(() =>
            {
                batch.AddRange(sent);
                sent.Clear();
            });
            await scene.Server.WaitPost(() =>
            {
                foreach (var message in batch)
                {
                    scene.Send(cy, message);
                }
            });
            await pair.RunTicksSync(10);
        }

        // Lets the client lay the page out, then checks every line of it.
        async Task Fits(string when)
        {
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
            {
                AssertTextFits(fragment, when);
                AssertButtonsTakeClicks(ui, fragment, when);
            });
        }

        try
        {
            await client.WaitAssertion(() =>
            {
                fragment = new VgContractsFragment();
                fragment.OnSend += sent.Add;
                // The room a program has in the PDA's window at its smallest.
                frame = new BoxContainer
                {
                    SetSize = new Vector2(488, 322),
                    HorizontalAlignment = Control.HAlignment.Left,
                    VerticalAlignment = Control.VAlignment.Top,
                };
                frame.AddChild(fragment);
                ui.RootControl.AddChild(frame);
            });

            // The app opens and asks for its book.
            await scene.Server.WaitPost(() =>
            {
                Ship(scene, "Skua", 40f, true, out _);
                scene.Em.EventBus.RaiseLocalEvent(cy.App, new CartridgeUiReadyEvent(cy.Pda));
            });
            await Fits("the empty list");

            await client.WaitAssertion(() =>
            {
                // A client has their own list and the form, and no board.
                Assert.That(Button(fragment, "wg-vg-contracts-ui-tab-mine").Lit, Is.True);
                var board = Loc.GetString("wg-vg-contracts-ui-tab-board");
                Assert.That(Tree(fragment).OfType<VgButton>().Any(b => b.VisibleInTree && b.Text == board), Is.False,
                    "A client was shown the Vipers' board tab.");
                Assert.That(Rows(fragment), Is.Empty);

                Press(Button(fragment, "wg-vg-contracts-ui-tab-new"));
                Press(Button(fragment, "wg-vg-contracts-ui-kind-button-custom"));
                Assert.That(Button(fragment, "wg-vg-contracts-ui-form-post").Disabled, Is.True, "An empty form could be posted.");

                Edit(fragment, "wg-vg-contracts-ui-form-title-hint").Text = "Escort the convoy";
                Edit(fragment, "wg-vg-contracts-ui-form-price-hint").Text = "6,000";
                Press(Button(fragment, "wg-vg-contracts-ui-mode-button-half"));
                var summary = Loc.GetString("wg-vg-contracts-ui-form-sum",
                    ("first", Loc.GetString("wg-vg-contracts-ui-form-sum-before", ("before", "3,000"))),
                    ("then", Loc.GetString("wg-vg-contracts-ui-form-sum-confirm", ("rest", "3,000"))));
                Assert.That(Labels(fragment), Has.Some.EqualTo(summary), "The form did not say when the money moves.");
            });
            await Fits("the form for other work");

            await client.WaitAssertion(() => Press(Button(fragment, "wg-vg-contracts-ui-kind-button-cull")));
            await Relay();
            await Fits("the crew picker");
            await client.WaitAssertion(() =>
            {
                var picker = Tree(fragment).OfType<OptionButton>().Single(b => b.VisibleInTree);
                Assert.That(picker.Filterable, Is.True);
                var search = Tree(picker.OptionsScroll).OfType<LineEdit>().Single();
                search.SetText("viPER", true);
                var rows = Tree(picker.OptionsScroll).OfType<Robust.Client.UserInterface.Controls.Button>().ToList();
                Assert.That(rows.Where(row => row.Visible).Select(row => row.Text), Is.EqualTo(new[] { "Vera Viper" }));
                Assert.That(rows.Select(row => row.Text), Does.Not.Contain("Cy Client"));
                picker.Select(rows.FindIndex(row => row.Text == "Vera Viper"));
                Press(Button(fragment, "wg-vg-contracts-ui-form-add"));
                Assert.That(Labels(fragment), Has.Some.EqualTo("Vera Viper"));
                Assert.That(search.Text, Is.Empty);
                Assert.That(picker.ItemCount, Is.EqualTo(rows.Count - 1));
                Press(Button(fragment, "wg-vg-contracts-ui-type-name"));
                Edit(fragment, "wg-vg-contracts-ui-person").Text = "Pat Pilot";
                Press(Button(fragment, "wg-vg-contracts-ui-form-add"));
                Assert.That(Labels(fragment), Has.Some.EqualTo("Pat Pilot"));
                Press(Button(fragment, "wg-vg-contracts-ui-browse"));
            });
            await Relay();
            await client.WaitAssertion(() =>
            {
                var picker = Tree(fragment).OfType<OptionButton>().Single(b => b.VisibleInTree);
                var rows = Tree(picker.OptionsScroll).OfType<Robust.Client.UserInterface.Controls.Button>();
                Assert.That(rows.Select(row => row.Text), Does.Not.Contain("Vera Viper"));
                Press(Button(fragment, "wg-vg-contracts-ui-kind-button-hull"));
            });
            await Relay();
            await client.WaitAssertion(() =>
            {
                var picker = Tree(fragment).OfType<OptionButton>().Single(b => b.VisibleInTree);
                Assert.That(picker.Filterable, Is.True);
                var rows = Tree(picker.OptionsScroll).OfType<Robust.Client.UserInterface.Controls.Button>().ToList();
                picker.Select(rows.FindIndex(row => row.Text == "Skua"));
                Press(Button(fragment, "wg-vg-contracts-ui-form-add"));
                Assert.That(Labels(fragment), Has.Some.EqualTo("Skua"));
            });
            await Fits("the form for hulls");

            await client.WaitAssertion(() =>
            {
                Press(Button(fragment, "wg-vg-contracts-ui-kind-button-custom"));
                Press(Button(fragment, "wg-vg-contracts-ui-form-post"));
                var post = sent.OfType<WGVgContractPostMessage>().Single();
                Assert.Multiple(() =>
                {
                    Assert.That(post.Kind, Is.EqualTo(WGVgContractKind.Custom));
                    Assert.That(post.PayMode, Is.EqualTo(WGVgPayMode.Half));
                    Assert.That(post.Price, Is.EqualTo(6_000));
                    Assert.That(post.Title, Is.EqualTo("Escort the convoy"));
                });
            });
            await Relay();

            await scene.Server.WaitAssertion(() =>
            {
                id = scene.Book.All.Single().Id;
                Assert.That(scene.Book.Get(id)!.Title, Is.EqualTo("Escort the convoy"));
                Assert.That(scene.Book.Quote(viper.Body, id, 9_000), Is.Null);
            });
            await Fits("the client's list");

            await client.WaitAssertion(() =>
            {
                // The post took the client back to their list, where the contract stands open.
                Assert.That(Button(fragment, "wg-vg-contracts-ui-tab-mine").Lit, Is.True);
                var row = Rows(fragment).Single();
                Assert.That(row.Status.Text, Is.EqualTo(Loc.GetString("wg-vg-contracts-ui-status-open")));
                Press(row);
            });
            await Relay();

            // The page shows the Vipers' price, and agreeing is one press.
            await Fits("the page of a priced contract");
            await client.WaitAssertion(() => Press(Button(fragment, "wg-vg-contracts-ui-agree", ("quote", "9,000"))));
            await Relay();

            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Book.Get(id)!.Price, Is.EqualTo(9_000));
                Assert.That(scene.Book.Accept(viper.Body, id), Is.Null);
                Assert.That(scene.Book.Say(viper.Body, id, "On our way."), Is.Null);
                Assert.That(scene.Book.JobDone(viper.Body, id), Is.Null);
            });

            // Leaving the page and opening it again asks for the book as it now stands.
            await client.WaitAssertion(() =>
            {
                Press(Button(fragment, "wg-vg-contracts-ui-back"));
                Press(Rows(fragment).Single());
            });
            await Relay();
            await Fits("the page of a reported job");

            await client.WaitAssertion(() =>
            {
                Assert.That(Said(fragment, "On our way."), Is.EqualTo(1), "The Vipers' line is not in the thread.");
                var page = PageBar(fragment);
                Assert.That(page.ValueTarget, Is.Zero, "A page just opened did not start at its letter.");
                Edit(fragment, "wg-vg-contracts-ui-say-vipers").Text = "Paid on arrival. The crews stand ready at the ring, lamps out, "
                    + "and answer to nobody but you until the last hauler is berthed and counted.";
                Press(Button(fragment, "wg-vg-contracts-ui-send"));
            });
            await Relay();
            await Fits("the page with a new line");

            await client.WaitAssertion(() =>
            {
                Assert.That(Said(fragment, "Paid on arrival."), Is.EqualTo(1), "The client's own line is not in the thread.");
                // The page is longer than its window here, and the new line has been brought into view.
                var page = PageBar(fragment);
                Assert.That(page.MaxValue, Is.GreaterThan(page.Page), "The page was expected to need scrolling.");
                Assert.That(page.IsAtEnd, Is.True, "A new line in the thread was left out of view.");

                // The reader goes back up to the letter.
                Tree(fragment).OfType<ScrollContainer>().Single(s => s.VisibleInTree).VScrollTarget = 0;
                Assert.That(page.IsAtEnd, Is.False);
            });

            // A full thread drops its oldest line for each new one, so the next book is no longer than the last.
            await scene.Server.WaitPost(() =>
            {
                var full = scene.Book.Book(cy.Body, id);
                var newest = full.Thread[^1];
                full.Thread.RemoveAt(0);
                full.Thread.Add(new WGVgMessageView
                {
                    Sender = newest.Sender,
                    FromVipers = true,
                    Text = "Last hauler berthed.",
                    At = newest.At + TimeSpan.FromSeconds(1),
                });
                scene.Em.EntityNetManager.SendSystemNetworkMessage(new WGVgContractsBookEvent(full), cy.Session.Channel);
            });
            await pair.RunTicksSync(10);
            await Fits("the page with a line in a full thread");

            await client.WaitAssertion(() =>
            {
                Assert.That(Said(fragment, "Last hauler berthed."), Is.EqualTo(1));
                Assert.That(Said(fragment, "On our way."), Is.Zero);
                Assert.That(PageBar(fragment).IsAtEnd, Is.True, "A new line in a full thread was left out of view.");
                Press(Button(fragment, "wg-vg-contracts-ui-confirm-job", ("rest", "4,500")));
            });
            await Relay();

            await scene.Server.WaitAssertion(() =>
            {
                Assert.That(scene.Book.Get(id)!.Closed, Is.EqualTo(WGVgCloseReason.Paid));
                Assert.That(scene.Book.Get(id)!.Thread, Has.Count.EqualTo(2));
                Assert.That(scene.Bank(viper), Is.EqualTo(9_000));

                // A second job is reported done and left unconfirmed, and a third waits for a signature.
                reported = scene.PostCustom(cy, 4_000, WGVgPayMode.After, "Quiet work");
                Assert.That(scene.Book.Accept(viper.Body, reported), Is.Null);
                Assert.That(scene.Book.JobDone(viper.Body, reported), Is.Null);
                waiting = scene.PostCustom(cy, 2_000, WGVgPayMode.Before, "More quiet work");
                Assert.That(waiting, Is.Not.Zero);
            });
            await Fits("the page of a paid contract");

            await client.WaitAssertion(() =>
            {
                // The closed contract's page reads as paid and takes no more lines.
                Assert.That(Labels(fragment), Has.Some.EqualTo(Loc.GetString("wg-vg-contracts-ui-status-paid", ("paid", "9,000"))));
                Assert.That(Tree(fragment).OfType<LineEdit>().Any(e => e.VisibleInTree), Is.False, "A closed contract still took lines.");

                // A client has no history tab.
                var tab = Loc.GetString("wg-vg-contracts-ui-tab-history");
                Assert.That(Tree(fragment).OfType<VgButton>().Any(b => b.Text == tab && b.Visible), Is.False, "A client was shown the history tab.");
            });

            // The same client is now sent a Viper's book, over the wire, to draw the Vipers' pages from.
            await scene.Server.WaitPost(() => scene.Em.EntityNetManager.SendSystemNetworkMessage(
                new WGVgContractsBookEvent(scene.Book.Book(viper.Body)), cy.Session.Channel));
            await pair.RunTicksSync(10);

            await client.WaitAssertion(() =>
            {
                // The paid contract stays open from the history, where a Viper sees its client and can do nothing to it.
                Press(Button(fragment, "wg-vg-contracts-ui-back"));
                Press(Button(fragment, "wg-vg-contracts-ui-tab-history"));
            });
            await Fits("the history, as a Viper reads it");

            await client.WaitAssertion(() =>
            {
                var row = Rows(fragment).Single();
                Assert.That(row.Status.Text, Is.EqualTo(Loc.GetString("wg-vg-contracts-ui-status-paid", ("paid", "9,000"))));
                Assert.That(Labels(fragment), Has.Some.EqualTo(Loc.GetString("wg-vg-contracts-ui-sub-board-closed",
                    ("client", "Cy Client"), ("reason", Loc.GetString("wg-vg-contracts-ui-closed-paid")))));
                Press(row);
            });
            // Opening the page brings the thread, so every line said on the contract can still be read.
            await scene.Server.WaitPost(() => scene.Em.EntityNetManager.SendSystemNetworkMessage(
                new WGVgContractsBookEvent(scene.Book.Book(viper.Body, id)), cy.Session.Channel));
            await Fits("the page of a closed contract, as a Viper reads it");

            await client.WaitAssertion(() =>
            {
                Assert.That(Said(fragment, "Paid on arrival."), Is.EqualTo(1), "A closed contract lost its thread.");
                Assert.That(Tree(fragment).OfType<VgButton>().Where(b => b.VisibleInTree).Select(b => b.Text),
                    Is.EqualTo(new[] { Loc.GetString("wg-vg-contracts-ui-back") }), "A closed contract offered a step.");
                Assert.That(Tree(fragment).OfType<LineEdit>().Any(e => e.VisibleInTree), Is.False, "A closed contract still took lines.");
                Press(Button(fragment, "wg-vg-contracts-ui-back"));
                sent.Clear();
                Press(Button(fragment, "wg-vg-contracts-ui-tab-board"));
            });
            await Fits("the board");

            await client.WaitAssertion(() =>
            {
                var rows = Rows(fragment);
                Assert.That(rows, Has.Count.EqualTo(2));
                Assert.That(rows[0].Status.Text, Is.EqualTo(Loc.GetString("wg-vg-contracts-ui-status-sign")));
                Assert.That(rows[1].Status.Text, Does.StartWith(Loc.GetString("wg-vg-contracts-ui-status-waiting-client")));

                // An open contract's page lets a Viper sign it or name the Group's price.
                Press(rows[0]);
            });
            await Fits("the page of an open contract, as a Viper reads it");

            await client.WaitAssertion(() =>
            {
                Press(Button(fragment, "wg-vg-contracts-ui-sign", ("price", "2,000")));
                Edit(fragment, "wg-vg-contracts-ui-quote-hint").Text = "7,500";
                Press(Button(fragment, "wg-vg-contracts-ui-quote"));
                var pressed = sent.OfType<WGVgContractActionMessage>().Select(m => (m.Action, m.Id, m.Amount)).ToList();
                Assert.That(pressed, Is.EqualTo(new[]
                {
                    (WGVgContractAction.View, waiting, 0),
                    (WGVgContractAction.Accept, waiting, 2_000),
                    (WGVgContractAction.Quote, waiting, 7_500),
                }));

                // A report alone never creates a debt.
                Press(Button(fragment, "wg-vg-contracts-ui-back"));
                Press(Button(fragment, "wg-vg-contracts-ui-tab-betrayers", ("count", 0)));
            });
            await Fits("the betrayers");

            await client.WaitAssertion(() =>
            {
                Assert.That(Tree(fragment).OfType<VgDebtRow>().Any(r => r.VisibleInTree), Is.False);
            });

            // The client confirms but cannot pay. The debt can be marked after the grace period.
            await scene.Server.WaitAssertion(() =>
            {
                scene.SetBank(cy, 0);
                Assert.That(scene.Book.Confirm(cy.Body, reported), Is.Not.Null);
                scene.Book.Get(reported)!.DueSince -= WGVgContractSystem.Grace;
                Assert.That(scene.Book.Mark(viper.Body, reported), Is.Null);
                scene.Em.EntityNetManager.SendSystemNetworkMessage(
                    new WGVgContractsBookEvent(scene.Book.Book(viper.Body)), cy.Session.Channel);
            });
            await Fits("the betrayers, with one marked");

            await client.WaitAssertion(() =>
            {
                Assert.That(Button(fragment, "wg-vg-contracts-ui-tab-betrayers", ("count", 1)).Lit, Is.True);
                var row = Tree(fragment).OfType<VgDebtRow>().Single(r => r.VisibleInTree);
                Assert.That(row.Owes.Text, Is.EqualTo(Loc.GetString("wg-vg-contracts-ui-owes", ("debt", "4,000"))));
                Assert.That(Button(fragment, "wg-vg-contracts-ui-pardon").Disabled, Is.True);
                var mark = Loc.GetString("wg-vg-contracts-ui-mark-short");
                Assert.That(Tree(fragment).OfType<VgButton>().Any(b => b.VisibleInTree && b.Text == mark), Is.False,
                    "A marked client was offered for marking again.");

                Press(Button(fragment, "wg-vg-contracts-ui-tab-board"));
                Assert.That(Rows(fragment).Select(r => r.Status.Text),
                    Has.Some.EqualTo(Loc.GetString("wg-vg-contracts-ui-status-owed", ("due", "4,000"))),
                    "The board still called for a mark on a client who has one.");
            });
            await Fits("the board, with a debt on it");
        }
        finally
        {
            await client.WaitPost(() => frame?.Orphan());
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>What a party who moves to another server leaves behind, in each state of a contract.</summary>
    [Test]
    public async Task MovingToAnotherServerCancels()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 0, true), ("Tia One", 0, false), ("Tom Two", 0, false));
        var (client, viper) = (scene[0], scene[1]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var total = scene.Total;
                var open = scene.PostCustom(client, 2000, WGVgPayMode.Secured);
                scene.Book.CancelFor(viper.Holder.User);
                Assert.That(scene.Book.Get(open)!.Live, Is.True, "Not theirs.");
                scene.Book.CancelFor(client.Holder.User);
                Assert.That(scene.Book.Get(open)!.Closed, Is.EqualTo(WGVgCloseReason.Withdrawn));

                var secured = scene.PostCustom(client, 2000, WGVgPayMode.Secured);
                scene.Act(viper, WGVgContractAction.Accept, secured);
                Assert.That(scene.Book.Binds(client.Holder.User) && scene.Book.Binds(viper.Holder.User), Is.True);
                scene.Book.CancelFor(client.Holder.User);
                Assert.That(scene.Book.Get(secured)!.Closed, Is.EqualTo(WGVgCloseReason.Cancelled));
                Assert.That(scene.Book.Get(secured)!.Reserved, Is.Zero);
                Assert.That(scene.Bank(client), Is.EqualTo(100_000));

                // One of two done, half paid before: the signer keeps what is for the done one.
                var rescue = scene.PostPeople(client, WGVgContractKind.Extraction, 4000, WGVgPayMode.Half, "Tia One", "Tom Two");
                Assert.That(scene.Book.Accept(viper.Body, rescue), Is.Null);
                var contract = scene.Book.Get(rescue)!;
                contract.Targets[0].State = WGVgTargetState.Done;
                contract.Due = 1000;
                scene.Book.CancelFor(viper.Holder.User);
                Assert.That(contract.Closed, Is.EqualTo(WGVgCloseReason.Dropped));
                Assert.That(scene.Bank(viper), Is.EqualTo(2000));
                Assert.That(scene.Bank(client), Is.EqualTo(98_000));

                // A debt that can't be paid doesn't keep the account, and stays on the book.
                var owed = scene.PostCustom(client, 2000, WGVgPayMode.After);
                Assert.That(scene.Book.Accept(viper.Body, owed), Is.Null);
                scene.Book.Get(owed)!.Due = 2000;
                scene.SetBank(client, 0);
                for (var i = 0; i < 4 && scene.Book.Binds(client.Holder.User); i++)
                    scene.Book.CancelFor(client.Holder.User);
                Assert.That(scene.Book.Binds(client.Holder.User), Is.False);
                Assert.That((scene.Book.Get(owed)!.Status, scene.Book.Get(owed)!.Due), Is.EqualTo((WGVgContractStatus.Owed, 2000)));
                scene.SetBank(client, 98_000);
                Assert.That(scene.Total, Is.EqualTo(total));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Reported work is paid for by a client who moves, also after a dispute, and not by one whose signer moves.</summary>
    [Test]
    public async Task AClientWhoMovesPaysForReportedWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Scene.Start(pair, ("Cy Client", 100_000, false), ("Vera Viper", 0, true));
        var (client, viper) = (scene[0], scene[1]);
        try
        {
            await scene.Server.WaitAssertion(() =>
            {
                var total = scene.Total;
                foreach (var (disputed, clientMoves) in new[] { (false, true), (true, true), (false, false) })
                {
                    var had = scene.Bank(viper);
                    var reported = scene.PostCustom(client, 2000, WGVgPayMode.Secured);
                    Assert.That(scene.Book.Accept(viper.Body, reported), Is.Null);
                    scene.Act(viper, WGVgContractAction.JobDone, reported);
                    if (disputed)
                        scene.Act(client, WGVgContractAction.Cancel, reported);
                    Assert.That(scene.Book.Get(reported)!.Status, Is.EqualTo(disputed ? WGVgContractStatus.Disputed : WGVgContractStatus.Awaiting));
                    scene.Book.CancelFor(clientMoves ? client.Holder.User : viper.Holder.User);
                    Assert.That(scene.Book.Get(reported)!.Closed, Is.EqualTo(clientMoves ? WGVgCloseReason.Paid : WGVgCloseReason.Dropped));
                    Assert.That(scene.Bank(viper), Is.EqualTo(clientMoves ? had + 2000 : had));
                }

                Assert.That(scene.Total, Is.EqualTo(total));
            });
        }
        finally
        {
            await scene.End();
        }

        await pair.CleanReturnAsync();
    }
}
